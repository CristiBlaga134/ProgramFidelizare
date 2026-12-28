using System.Text;
using Fidelizare.Core.Abstractions;
using Fidelizare.Core.Model;

namespace Fidelizare.Core.Services;

/// <summary>Datele necesare pentru a înregistra o vânzare.</summary>
public sealed class PurchaseRequest
{
    public int CustomerId { get; init; }

    /// <summary>Valoarea coșului înainte de reduceri.</summary>
    public decimal GrossAmount { get; init; }

    /// <summary>Reducerea comercială aplicată, în lei. Reducerile din puncte se adaugă separat.</summary>
    public decimal DiscountAmount { get; init; }

    /// <summary>
    /// Recompensa folosită la acest bon. Se acordă în aceeași tranzacție cu vânzarea:
    /// ori se întâmplă amândouă, ori niciuna, deci nu rămân puncte scăzute fără bon.
    /// </summary>
    public int? RewardId { get; init; }

    public string? ReceiptNumber { get; init; }

    /// <summary>Momentul vânzării. Null înseamnă acum.</summary>
    public DateTime? OccurredAt { get; init; }
}

/// <summary>Ce s-a întâmplat efectiv la înregistrarea vânzării, pentru mesajul de la casă.</summary>
public sealed class PurchaseOutcome
{
    public required Purchase Purchase { get; init; }
    public required CustomerSummary Summary { get; init; }
    public int PointsEarned { get; init; }

    /// <summary>Completat dacă vânzarea a dus clientul pe un nivel superior.</summary>
    public Tier? PromotedToTier { get; init; }

    /// <summary>Recompensa folosită la acest bon, dacă a fost aleasă una.</summary>
    public Redemption? Redemption { get; init; }
}

/// <summary>Ce i se poate propune clientului la casă: ce are voie să folosească și cât mai are până la următoarea.</summary>
public sealed class RewardOffer
{
    /// <summary>
    /// Recompensele pentru care clientul are puncte și nivel. Cele cu bon minim sunt
    /// incluse: la momentul întrebării, bonul nu a fost încă tastat.
    /// </summary>
    public IReadOnlyList<Reward> Available { get; init; } = [];

    /// <summary>Cea mai apropiată recompensă pentru care nu îi ajung punctele.</summary>
    public Reward? Next { get; init; }

    public int PointsToNext { get; init; }
}

/// <summary>
/// Ultima operațiune a unui operator la casă, cât timp o mai poate anula singur: un
/// bon, eventual cu reducerea folosită pe el, sau un produs gratuit dat fără bon.
/// </summary>
public sealed class UndoableSale
{
    public required Customer Customer { get; init; }

    /// <summary>Null dacă s-a dat doar un produs gratuit.</summary>
    public Purchase? Purchase { get; init; }

    public Redemption? Redemption { get; init; }

    public DateTime OccurredAt => Purchase?.OccurredAt ?? Redemption!.OccurredAt;
}

/// <summary>Un client deja înscris cu același telefon sau e-mail.</summary>
public sealed record ExistingCustomer(Customer Customer, bool SamePhone);

/// <summary>Datele necesare pentru a acorda o recompensă.</summary>
public sealed class RedeemRequest
{
    public int CustomerId { get; init; }
    public int RewardId { get; init; }

    /// <summary>Valoarea coșului pe care se aplică reducerea.</summary>
    public decimal BasketAmount { get; init; }

    public string? ReceiptNumber { get; init; }
}

/// <summary>Datele necesare pentru returul unei părți dintr-un bon.</summary>
public sealed class ReturnRequest
{
    public int PurchaseId { get; init; }

    /// <summary>Valoarea produselor returnate, în lei.</summary>
    public decimal Amount { get; init; }

    public string Reason { get; init; } = string.Empty;
}

public sealed class ReturnOutcome
{
    public required PurchaseReturn Return { get; init; }
    public required Purchase Purchase { get; init; }
    public required CustomerSummary Summary { get; init; }

    /// <summary>Adevărat dacă returul a epuizat bonul, care s-a închis ca anulat.</summary>
    public bool FullyReturned { get; init; }
}

public sealed class RedemptionOutcome
{
    public required Redemption Redemption { get; init; }
    public required CustomerSummary Summary { get; init; }
    public decimal DiscountValue { get; init; }
}

/// <summary>
/// Toate operațiunile programului de fidelizare. Fiecare metodă publică deschide
/// o singură tranzacție și o confirmă la final, deci o operațiune reușește complet
/// sau nu lasă nicio urmă.
/// </summary>
public sealed class LoyaltyService
{
    private readonly IUnitOfWorkFactory _factory;
    private readonly IClock _clock;

    public LoyaltyService(IUnitOfWorkFactory factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    // ---------------------------------------------------------------- Reguli

    public LoyaltyRules GetRules()
    {
        using var uow = _factory.Create();
        return LoyaltyRules.Load(uow.Settings);
    }

    public IReadOnlyList<Tier> GetTiers()
    {
        using var uow = _factory.Create();
        return uow.Tiers.GetAll();
    }

    public OperationResult SaveRules(LoyaltyRules rules, AppUser actor)
    {
        if (!actor.CanConfigureProgram)
            return OperationResult.Fail("Doar administratorul poate schimba regulile programului.");

        var errors = rules.Validate();
        if (errors.Count > 0)
            return OperationResult.Fail(string.Join(Environment.NewLine, errors));

        using var uow = _factory.Create();
        var before = LoyaltyRules.Load(uow.Settings);
        rules.Save(uow.Settings);

        WriteAudit(uow, actor, "RulesChanged", "Settings", null, DescribeRuleChanges(before, rules));
        uow.Commit();
        return OperationResult.Ok();
    }

    // --------------------------------------------------------------- Clienți

    public IReadOnlyList<Customer> SearchCustomers(CustomerQuery query)
    {
        using var uow = _factory.Create();
        return uow.Customers.Search(query);
    }

    /// <summary>
    /// Caută clientul după telefon sau e-mail, scrise complet. Este drumul rapid de la
    /// casă, fără a deschide o listă. Merge și codul intern, din fișierele exportate.
    /// </summary>
    public Customer? FindExact(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        text = text.Trim();

        using var uow = _factory.Create();

        var byCode = uow.Customers.GetByCardCode(text);
        if (byCode is not null)
            return byCode;

        if (text.Contains('@'))
        {
            // Același e-mail poate fi al mai multor clienți. Atunci alege casierul din listă.
            var sameEmail = FindByEmail(uow, text);
            return sameEmail.Count == 1 ? sameEmail[0] : null;
        }

        var phone = NormalizePhone(text);
        return phone.Length >= 6 ? uow.Customers.GetByPhone(phone) : null;
    }

    private static List<Customer> FindByEmail(IUnitOfWork uow, string email) =>
        uow.Customers.Search(new CustomerQuery { SearchText = email.Trim() })
            .Where(c => string.Equals(c.Email, email.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>
    /// Clientul care are deja acest telefon sau e-mail. Telefonul este unic, deci
    /// oprește înscrierea; e-mailul poate fi al familiei, deci doar se semnalează.
    /// </summary>
    public ExistingCustomer? FindExisting(string? phone, string? email)
    {
        using var uow = _factory.Create();

        if (NormalizePhoneOrNull(phone) is { } normalized && uow.Customers.GetByPhone(normalized) is { } samePhone)
            return new ExistingCustomer(samePhone, SamePhone: true);

        return !string.IsNullOrWhiteSpace(email) && FindByEmail(uow, email).FirstOrDefault() is { } sameEmail
            ? new ExistingCustomer(sameEmail, SamePhone: false)
            : null;
    }

    public CustomerSummary? GetSummary(int customerId)
    {
        using var uow = _factory.Create();
        return BuildSummary(uow, customerId);
    }

    /// <summary>
    /// Înscrierea unui client venit la casă. Telefonul sau e-mailul este obligatoriu:
    /// fără el, clientul se mai găsește data viitoare doar după nume.
    /// Importul și datele demonstrative folosesc direct <see cref="EnrollCustomer"/>,
    /// fiindcă listele vechi nu au mereu datele de contact.
    /// </summary>
    public OperationResult<Customer> EnrollAtCounter(Customer customer, AppUser actor)
    {
        if (string.IsNullOrWhiteSpace(customer.Phone) && string.IsNullOrWhiteSpace(customer.Email))
            return OperationResult<Customer>.Fail("Completează telefonul sau e-mailul clientului.");

        return EnrollCustomer(customer, actor);
    }

    /// <param name="grantWelcomeBonus">
    /// Fals la importul clienților existenți: ei și-au făcut deja cumpărăturile,
    /// iar un bonus de bun venit acordat retroactiv ar denatura soldurile.
    /// </param>
    public OperationResult<Customer> EnrollCustomer(
        Customer customer, AppUser actor, bool grantWelcomeBonus = true)
    {
        var validation = ValidateCustomer(customer);
        if (validation is not null)
            return OperationResult<Customer>.Fail(validation);

        using var uow = _factory.Create();
        var rules = LoyaltyRules.Load(uow.Settings);
        var now = _clock.Now;

        customer.CardCode = string.IsNullOrWhiteSpace(customer.CardCode)
            ? NextCardCode(uow, rules)
            : customer.CardCode.Trim();

        customer.Phone = NormalizePhoneOrNull(customer.Phone);
        customer.Email = string.IsNullOrWhiteSpace(customer.Email) ? null : customer.Email.Trim();
        customer.EnrolledAt = now;
        customer.IsActive = true;

        if (customer.MarketingConsent && customer.ConsentAt is null)
            customer.ConsentAt = now;

        if (uow.Customers.CardCodeExists(customer.CardCode))
            return OperationResult<Customer>.Fail($"Codul de client {customer.CardCode} este deja folosit.");

        if (customer.Phone is not null && uow.Customers.PhoneExists(customer.Phone))
            return OperationResult<Customer>.Fail("Există deja un client înscris cu acest număr de telefon.");

        var fieldError = ValidateCustomValues(uow, customer);
        if (fieldError is not null)
            return OperationResult<Customer>.Fail(fieldError);

        customer.Id = uow.Customers.Insert(customer);
        uow.CustomFields.SetValues(customer.Id, customer.CustomValues);

        if (grantWelcomeBonus && rules.WelcomeBonusPoints > 0)
        {
            GrantPoints(
                uow,
                customer.Id,
                rules.WelcomeBonusPoints,
                PointLotSource.Welcome,
                PointTransactionType.Welcome,
                now,
                rules.GetExpiryDate(now),
                actor,
                "Bonus la înscrierea în program");
        }

        WriteAudit(uow, actor, "CustomerEnrolled", "Customer", customer.Id,
            customer.FullName);

        uow.Commit();
        return OperationResult<Customer>.Ok(customer);
    }

    /// <summary>
    /// Schimbă telefonul sau e-mailul clientului aflat la casă. Este singura modificare
    /// pe care o poate face casierul: clientul și-a schimbat numărul, iar fără el nu
    /// mai poate fi găsit data viitoare. Ce era și ce a devenit rămâne în jurnal.
    /// </summary>
    public OperationResult<Customer> UpdateContact(int customerId, string? phone, string? email, AppUser actor)
    {
        if (string.IsNullOrWhiteSpace(phone) && string.IsNullOrWhiteSpace(email))
            return OperationResult<Customer>.Fail("Trebuie să rămână cel puțin telefonul sau e-mailul.");

        using var uow = _factory.Create();

        var before = uow.Customers.GetById(customerId);
        var customer = uow.Customers.GetById(customerId);

        if (before is null || customer is null)
            return OperationResult<Customer>.Fail("Clientul nu a fost găsit.");

        if (!customer.IsActive)
            return OperationResult<Customer>.Fail("Contul este dezactivat. Cheamă responsabilul.");

        // Un text fără cifre ar deveni „fără telefon” la normalizare, pe tăcute.
        if (!string.IsNullOrWhiteSpace(phone) && NormalizePhone(phone).Length == 0)
            return OperationResult<Customer>.Fail("Numărul de telefon nu pare valid.");

        customer.Phone = NormalizePhoneOrNull(phone);
        customer.Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();

        if (ValidateCustomer(customer) is { } error)
            return OperationResult<Customer>.Fail(error);

        if (customer.Phone is not null && uow.Customers.PhoneExists(customer.Phone, customer.Id))
            return OperationResult<Customer>.Fail("Numărul de telefon este folosit de alt client.");

        uow.Customers.Update(customer);
        WriteAudit(uow, actor, "CustomerUpdated", "Customer", customer.Id, DescribeCustomerChanges(before, customer));

        uow.Commit();
        return OperationResult<Customer>.Ok(customer);
    }

    public OperationResult UpdateCustomer(Customer customer, AppUser actor)
    {
        if (!actor.CanManagePoints)
            return OperationResult.Fail("Modificarea datelor unui client necesită drepturi de responsabil.");

        var validation = ValidateCustomer(customer);
        if (validation is not null)
            return OperationResult.Fail(validation);

        using var uow = _factory.Create();

        var existing = uow.Customers.GetById(customer.Id);
        if (existing is null)
            return OperationResult.Fail("Clientul nu mai există în baza de date.");

        customer.CardCode = customer.CardCode.Trim();
        customer.Phone = NormalizePhoneOrNull(customer.Phone);
        customer.Email = string.IsNullOrWhiteSpace(customer.Email) ? null : customer.Email.Trim();

        if (uow.Customers.CardCodeExists(customer.CardCode, customer.Id))
            return OperationResult.Fail($"Codul de client {customer.CardCode} este folosit de alt client.");

        if (customer.Phone is not null && uow.Customers.PhoneExists(customer.Phone, customer.Id))
            return OperationResult.Fail("Numărul de telefon este folosit de alt client.");

        if (customer.MarketingConsent && !existing.MarketingConsent)
            customer.ConsentAt = _clock.Now;
        else if (!customer.MarketingConsent)
            customer.ConsentAt = null;

        // Câmpurile de sistem nu se lasă pe seama interfeței.
        customer.EnrolledAt = existing.EnrolledAt;
        customer.LastBirthdayBonusYear = existing.LastBirthdayBonusYear;

        var fieldError = ValidateCustomValues(uow, customer);
        if (fieldError is not null)
            return OperationResult.Fail(fieldError);

        uow.Customers.Update(customer);
        uow.CustomFields.SetValues(customer.Id, customer.CustomValues);

        WriteAudit(uow, actor, "CustomerUpdated", "Customer", customer.Id,
            DescribeCustomerChanges(existing, customer));

        uow.Commit();
        return OperationResult.Ok();
    }

    /// <summary>Clienții anonimizați primesc acest prefix în locul codului intern.</summary>
    public const string AnonymizedCardPrefix = "ANON-";

    /// <summary>
    /// Anonimizează un client, la cererea lui de ștergere a datelor (GDPR, art. 17).
    ///
    /// Clientul nu se șterge: cumpărăturile lui fac parte din rapoartele magazinului
    /// și din calculul punctelor altor perioade. Se șterg în schimb toate datele care
    /// îl identifică: numele, telefonul, e-mailul, data nașterii, observațiile,
    /// câmpurile proprii și codul intern. Numele dispare și din jurnalul de
    /// operațiuni și din notele istoricului de puncte, unde fusese scris ca text.
    /// Punctele rămase se anulează, fiindcă nu mai are cine să le folosească.
    ///
    /// Operațiunea nu se poate desface, deci o face doar administratorul.
    /// </summary>
    public OperationResult AnonymizeCustomer(int customerId, string reason, AppUser actor)
    {
        if (!actor.CanConfigureProgram)
            return OperationResult.Fail("Anonimizarea unui client necesită drepturi de administrator.");

        if (string.IsNullOrWhiteSpace(reason))
            return OperationResult.Fail("Motivul anonimizării este obligatoriu, de exemplu data cererii clientului.");

        using var uow = _factory.Create();

        var customer = uow.Customers.GetById(customerId);
        if (customer is null)
            return OperationResult.Fail("Clientul nu a fost găsit.");

        if (customer.CardCode.StartsWith(AnonymizedCardPrefix, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Fail("Clientul este deja anonimizat.");

        var now = _clock.Now;
        var placeholder = $"Client anonimizat #{customer.Id}";

        // Textele de căutat în jurnal, de la cel mai lung la cel mai scurt, ca „Popescu
        // Ioana” să fie înlocuit întreg înainte ca vreo bucată din el să fie atinsă.
        var identifying = new[]
            {
                customer.FullName,
                $"{customer.FirstName} {customer.LastName}".Trim(),
                customer.Phone,
                customer.Email,
                customer.CardCode,
            }
            .Where(t => !string.IsNullOrWhiteSpace(t) && t!.Trim().Length >= 4)
            .Select(t => t!.Trim())
            .Distinct()
            .OrderByDescending(t => t.Length)
            .ToList();

        var balance = uow.Points.GetBalance(customer.Id);
        if (balance > 0)
        {
            var consumed = ConsumeLots(uow, customer.Id, balance);

            var transactionId = uow.Points.InsertTransaction(new PointTransaction
            {
                CustomerId = customer.Id,
                Type = PointTransactionType.AdjustmentMinus,
                Points = -balance,
                BalanceAfter = uow.Points.GetBalance(customer.Id),
                OccurredAt = now,
                UserId = actor.Id,
                UserName = actor.Username,
                Note = "Puncte anulate la anonimizarea clientului",
            });

            foreach (var (lot, taken) in consumed)
            {
                uow.Points.InsertConsumption(new PointLotConsumption
                {
                    PointLotId = lot.Id,
                    PointTransactionId = transactionId,
                    Points = taken,
                    OccurredAt = now,
                });
            }
        }

        foreach (var text in identifying)
        {
            uow.Audit.ReplaceInDetails(text, placeholder);
            uow.Points.ReplaceInNotes(customer.Id, text, placeholder);
        }

        customer.LastName = "Client anonimizat";
        customer.FirstName = $"#{customer.Id}";
        customer.CardCode = AnonymizedCardPrefix + customer.Id;
        customer.Phone = null;
        customer.Email = null;
        customer.BirthDate = null;
        customer.Notes = null;
        customer.MarketingConsent = false;
        customer.ConsentAt = null;
        customer.LastBirthdayBonusYear = null;
        customer.IsActive = false;
        customer.CustomValues.Clear();

        uow.Customers.Update(customer);
        uow.CustomFields.SetValues(customer.Id, customer.CustomValues);

        // Motivul se scrie așa cum l-a dat administratorul; interfața cere ca el să
        // nu conțină numele clientului.
        WriteAudit(uow, actor, "CustomerAnonymized", "Customer", customer.Id,
            $"{placeholder}, {balance} puncte anulate. Motiv: {reason.Trim()}");

        uow.Commit();
        return OperationResult.Ok();
    }

    public static bool IsAnonymized(Customer customer) =>
        customer.CardCode.StartsWith(AnonymizedCardPrefix, StringComparison.OrdinalIgnoreCase);

    // -------------------------------------------------------------- Vânzări

    /// <summary>
    /// Înregistrează o vânzare și acordă punctele corespunzătoare. Punctele se
    /// calculează cu multiplicatorul nivelului pe care clientul îl avea în
    /// momentul vânzării, nu cu cel la care ajunge după ea.
    /// </summary>
    public OperationResult<PurchaseOutcome> RecordPurchase(PurchaseRequest request, AppUser actor)
    {
        if (request.GrossAmount <= 0)
            return OperationResult<PurchaseOutcome>.Fail("Valoarea bonului trebuie să fie mai mare decât zero.");

        if (request.DiscountAmount < 0)
            return OperationResult<PurchaseOutcome>.Fail("Reducerea nu poate fi negativă.");

        if (request.DiscountAmount > request.GrossAmount)
            return OperationResult<PurchaseOutcome>.Fail("Reducerea nu poate depăși valoarea bonului.");

        using var uow = _factory.Create();

        var customer = uow.Customers.GetById(request.CustomerId);
        if (customer is null)
            return OperationResult<PurchaseOutcome>.Fail("Clientul nu a fost găsit.");

        if (!customer.IsActive)
            return OperationResult<PurchaseOutcome>.Fail("Clientul este dezactivat și nu poate acumula puncte.");

        var receipt = string.IsNullOrWhiteSpace(request.ReceiptNumber) ? null : request.ReceiptNumber.Trim();
        if (receipt is not null && uow.Purchases.ReceiptNumberExists(receipt))
            return OperationResult<PurchaseOutcome>.Fail($"Bonul {receipt} a fost deja înregistrat.");

        var occurredAt = request.OccurredAt ?? _clock.Now;
        if (occurredAt > _clock.Now.AddMinutes(5))
            return OperationResult<PurchaseOutcome>.Fail("Data vânzării nu poate fi în viitor.");

        var rules = LoyaltyRules.Load(uow.Settings);
        var tiers = uow.Tiers.GetAll();

        var tierBefore = ResolveTier(uow, customer.Id, rules, tiers, occurredAt);

        var discountTotal = request.DiscountAmount;
        Redemption? redemption = null;

        if (request.RewardId is { } rewardId)
        {
            // Recompensa se socotește înaintea vânzării: se plătește cu punctele pe
            // care clientul le are deja, nu cu cele aduse de bonul acesta.
            var redeemed = Redeem(
                uow, customer, rewardId, request.GrossAmount - request.DiscountAmount, receipt, rules, tiers, actor);

            if (redeemed.Failed)
                return OperationResult<PurchaseOutcome>.Fail(redeemed.Error!);

            redemption = redeemed.Value!;

            // Produsul gratuit se predă separat; valoarea lui nu scade bonul.
            if (redemption.Kind != RewardKind.FreeProduct)
                discountTotal += redemption.DiscountValue;
        }

        var net = Math.Round(request.GrossAmount - discountTotal, 2, MidpointRounding.AwayFromZero);

        // Dacă mai multe campanii se suprapun, se aplică cea mai generoasă. Produsul
        // lor ar duce la multiplicatori pe care nimeni nu i-a intenționat.
        var campaign = uow.Campaigns.GetRunningOn(occurredAt)
            .Where(c => c.AppliesTo(occurredAt, net))
            .OrderByDescending(c => c.Multiplier)
            .FirstOrDefault();

        var campaignMultiplier = campaign?.Multiplier ?? 1m;
        var points = PointsCalculator.PointsForPurchase(
            net, tierBefore.EarnMultiplier * campaignMultiplier, rules);

        var purchase = new Purchase
        {
            CustomerId = customer.Id,
            ReceiptNumber = receipt,
            GrossAmount = Math.Round(request.GrossAmount, 2, MidpointRounding.AwayFromZero),
            DiscountAmount = Math.Round(discountTotal, 2, MidpointRounding.AwayFromZero),
            NetAmount = net,
            PointsEarned = points,
            TierAtPurchase = tierBefore.Name,
            MultiplierApplied = tierBefore.EarnMultiplier,
            CampaignName = campaign?.Name,
            CampaignMultiplier = campaignMultiplier,
            OccurredAt = occurredAt,
            RecordedByUserId = actor.Id,
            RecordedByUserName = actor.Username,
        };

        purchase.Id = uow.Purchases.Insert(purchase);

        // Fără legătura aceasta, anularea bonului nu ar ști ce puncte să întoarcă.
        if (redemption is not null)
            uow.Points.LinkTransactionToPurchase(redemption.PointTransactionId, purchase.Id);

        if (points > 0)
        {
            GrantPoints(
                uow,
                customer.Id,
                points,
                PointLotSource.Purchase,
                PointTransactionType.Earned,
                occurredAt,
                rules.GetExpiryDate(occurredAt),
                actor,
                $"Cumpărare de {net:0.##} lei" + (receipt is null ? "" : $", bon {receipt}"),
                purchaseId: purchase.Id);
        }

        var summary = BuildSummary(uow, customer.Id)!;
        var promoted = summary.Tier.Threshold > tierBefore.Threshold ? summary.Tier : null;

        WriteAudit(uow, actor, "PurchaseRecorded", "Purchase", purchase.Id,
            $"Client {customer.FullName}, net {net:0.##} lei, {points} puncte");

        uow.Commit();

        return OperationResult<PurchaseOutcome>.Ok(new PurchaseOutcome
        {
            Purchase = purchase,
            Summary = summary,
            PointsEarned = points,
            PromotedToTier = promoted,
            Redemption = redemption,
        });
    }

    /// <summary>
    /// Anulează o vânzare și retrage punctele acordate. Punctele plătite pentru
    /// reducerea de pe același bon se întorc la client. Dacă între timp clientul a
    /// cheltuit punctele primite, se retrag din loturile rămase, în ordinea expirării.
    /// Dacă nici acestea nu ajung, soldul coboară la zero și diferența rămasă se
    /// consemnează — nu se lasă un sold negativ, care ar bloca clientul la casă.
    /// </summary>
    public OperationResult VoidPurchase(int purchaseId, string reason, AppUser actor)
    {
        if (!actor.CanManagePoints)
            return OperationResult.Fail("Anularea unei vânzări necesită drepturi de responsabil.");

        if (string.IsNullOrWhiteSpace(reason))
            return OperationResult.Fail("Motivul anulării este obligatoriu.");

        using var uow = _factory.Create();

        var purchase = uow.Purchases.GetById(purchaseId);
        if (purchase is null)
            return OperationResult.Fail("Vânzarea nu a fost găsită.");

        if (purchase.IsVoided)
            return OperationResult.Fail("Vânzarea este deja anulată.");

        var shortfall = VoidSale(uow, purchase, reason.Trim(), actor);
        uow.Commit();

        return shortfall > 0
            ? OperationResult.Fail(
                $"Vânzarea a fost anulată, dar {shortfall} puncte fuseseră deja consumate și nu au putut fi retrase. " +
                "Soldul clientului a fost adus la zero.")
            : OperationResult.Ok();
    }

    /// <summary>
    /// Desface un bon în tranzacția apelantului, cu tot cu recompensa folosită pe el.
    /// Întoarce câte puncte nu au mai putut fi retrase.
    /// </summary>
    private int VoidSale(IUnitOfWork uow, Purchase purchase, string reason, AppUser actor)
    {
        var now = _clock.Now;

        // Întâi se întorc punctele folosite, apoi se retrag cele primite: în ordinea
        // inversă, un client cu soldul golit de recompensă ar părea că nu are de unde.
        if (uow.Redemptions.GetForPurchase(purchase.Id) is { } redemption)
            RestoreRedemption(uow, redemption, reason, actor, now);

        // Punctele retrase deja prin retururi parțiale nu se mai retrag o dată.
        var toReverse = Math.Max(0, purchase.PointsEarned - purchase.PointsReturned);

        var shortfall = RetractPurchasePoints(
            uow, purchase, toReverse, PointTransactionType.ReversalOfEarning,
            $"Anulare vânzare din {purchase.OccurredAt:dd.MM.yyyy}: {reason}", actor, now);

        purchase.IsVoided = true;
        purchase.VoidedAt = now;
        purchase.VoidReason = reason;
        uow.Purchases.Update(purchase);

        WriteAudit(uow, actor, "PurchaseVoided", "Purchase", purchase.Id,
            $"Net {purchase.NetAmount:0.##} lei, {toReverse} puncte retrase" +
            (shortfall > 0 ? $" (lipsă {shortfall})" : "") + $". Motiv: {reason}");

        return shortfall;
    }

    // ------------------------------------------------------------ „Am greșit”

    private const string UndoReason = "Greșeală la casă, corectată pe loc";

    /// <summary>
    /// Ultima operațiune a operatorului, dacă o mai poate anula singur. Null dacă a
    /// trecut intervalul, dacă ultima a fost deja anulată sau dacă s-a făcut retur pe
    /// ea: „Am greșit” desface un singur pas, nu umblă prin istoric.
    /// </summary>
    public UndoableSale? GetUndoableSale(AppUser actor)
    {
        using var uow = _factory.Create();
        return FindUndoableSale(uow, actor);
    }

    private UndoableSale? FindUndoableSale(IUnitOfWork uow, AppUser actor)
    {
        var minutes = LoyaltyRules.Load(uow.Settings).SelfVoidMinutes;
        if (minutes <= 0)
            return null;

        var now = _clock.Now;
        var from = now.AddMinutes(-minutes);
        var to = now.AddMinutes(1);

        var purchase = uow.Purchases.GetBetween(from, to)
            .LastOrDefault(p => p.RecordedByUserId == actor.Id);

        // Produsele date fără bon. Recompensele de pe un bon se anulează odată cu el.
        var gift = uow.Redemptions.GetBetween(from, to)
            .LastOrDefault(r => r.UserId == actor.Id &&
                                uow.Points.GetPurchaseOfTransaction(r.PointTransactionId) is null);

        if (gift is not null && (purchase is null || IsGiftLast(uow, actor, gift, purchase)))
        {
            return !gift.IsVoided && uow.Customers.GetById(gift.CustomerId) is { } giftCustomer
                ? new UndoableSale { Customer = giftCustomer, Redemption = gift }
                : null;
        }

        if (purchase is null || purchase.IsVoided || purchase.HasReturns ||
            uow.Customers.GetById(purchase.CustomerId) is not { } customer)
        {
            return null;
        }

        return new UndoableSale
        {
            Customer = customer,
            Purchase = purchase,
            Redemption = uow.Redemptions.GetForPurchase(purchase.Id),
        };
    }

    /// <summary>
    /// Dacă produsul gratuit s-a dat după bon. Orele se păstrează la secundă, deci la
    /// egalitate decide jurnalul, unde operațiunile stau în ordinea în care s-au făcut.
    /// </summary>
    private static bool IsGiftLast(IUnitOfWork uow, AppUser actor, Redemption gift, Purchase purchase)
    {
        if (gift.OccurredAt != purchase.OccurredAt)
            return gift.OccurredAt > purchase.OccurredAt;

        var last = uow.Audit.GetBetween(gift.OccurredAt, gift.OccurredAt.AddSeconds(1))
            .Where(a => a.UserId == actor.Id && a.Action is ("PurchaseRecorded" or "RewardRedeemed"))
            .MaxBy(a => a.Id);

        return last?.Action == "RewardRedeemed";
    }

    /// <summary>
    /// Anulează ultima operațiune a operatorului, exact cea arătată pe ecran. Dacă
    /// între timp a trecut intervalul sau s-a înregistrat altceva, nu anulează nimic.
    /// </summary>
    public OperationResult<CustomerSummary> UndoSale(UndoableSale shown, AppUser actor)
    {
        using var uow = _factory.Create();

        var current = FindUndoableSale(uow, actor);

        if (current is null ||
            current.Purchase?.Id != shown.Purchase?.Id ||
            current.Redemption?.Id != shown.Redemption?.Id)
        {
            return OperationResult<CustomerSummary>.Fail(
                "Operațiunea nu se mai poate anula de la casă. Cheamă responsabilul.");
        }

        if (current.Purchase is not null)
            VoidSale(uow, current.Purchase, UndoReason, actor);
        else
            RestoreRedemption(uow, current.Redemption!, UndoReason, actor, _clock.Now);

        var summary = BuildSummary(uow, current.Customer.Id)!;
        uow.Commit();

        return OperationResult<CustomerSummary>.Ok(summary);
    }

    // ---------------------------------------------------------------- Retururi

    public Purchase? GetPurchase(int purchaseId)
    {
        using var uow = _factory.Create();
        return uow.Purchases.GetById(purchaseId);
    }

    /// <summary>Bonul după numărul lui, pentru returul pornit de la casă cu bonul în mână.</summary>
    public Purchase? FindPurchaseByReceipt(string receiptNumber)
    {
        if (string.IsNullOrWhiteSpace(receiptNumber))
            return null;

        using var uow = _factory.Create();
        return uow.Purchases.GetByReceiptNumber(receiptNumber.Trim());
    }

    /// <summary>Ultimele bonuri ale clientului din care se mai poate returna ceva, cel mai nou primul.</summary>
    public IReadOnlyList<Purchase> GetReturnablePurchases(int customerId, int take = 30)
    {
        using var uow = _factory.Create();
        return uow.Purchases.GetForCustomer(customerId, take)
            .Where(p => !p.IsVoided && p.RemainingAmount > 0)
            .ToList();
    }

    public IReadOnlyList<PurchaseReturn> GetReturns(int purchaseId)
    {
        using var uow = _factory.Create();
        return uow.Purchases.GetReturnsForPurchase(purchaseId);
    }

    /// <summary>
    /// Returul unei părți dintr-un bon, sau al întregului rest. Se retrag punctele
    /// proporționale cu suma returnată, iar suma iese și din rulajul pe care se
    /// calculează nivelul. Când tot bonul a fost returnat, bonul se închide ca
    /// anulat, ca să nu mai conteze nici la numărul de cumpărături.
    ///
    /// Ca la anulare, dacă punctele au fost deja cheltuite, soldul coboară la zero
    /// și nu devine negativ; diferența rămâne consemnată pe retur.
    ///
    /// Spre deosebire de anulare, returul îl poate face și casierul: clientul vine
    /// cu produsele când e deschis magazinul, iar responsabilul poate să nu fie
    /// acolo. Operatorul rămâne trecut pe retur și în jurnalul de operațiuni.
    /// </summary>
    public OperationResult<ReturnOutcome> ReturnPurchase(ReturnRequest request, AppUser actor)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return OperationResult<ReturnOutcome>.Fail("Motivul returului este obligatoriu.");

        var amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return OperationResult<ReturnOutcome>.Fail("Suma returnată trebuie să fie mai mare decât zero.");

        using var uow = _factory.Create();

        var purchase = uow.Purchases.GetById(request.PurchaseId);
        if (purchase is null)
            return OperationResult<ReturnOutcome>.Fail("Vânzarea nu a fost găsită.");

        if (purchase.IsVoided)
            return OperationResult<ReturnOutcome>.Fail(
                purchase.HasReturns && purchase.RemainingAmount == 0
                    ? "Bonul a fost deja returnat integral."
                    : "Vânzarea este anulată, nu se mai poate face retur pe ea.");

        if (amount > purchase.RemainingAmount)
            return OperationResult<ReturnOutcome>.Fail(
                $"Suma returnată depășește ce a rămas din bon ({purchase.RemainingAmount:N2} lei).");

        var now = _clock.Now;
        var reason = request.Reason.Trim();
        var points = PointsCalculator.PointsToReverseForReturn(purchase, amount);

        var shortfall = RetractPurchasePoints(
            uow, purchase, points, PointTransactionType.Return,
            $"Retur {amount:0.##} lei din bonul din {purchase.OccurredAt:dd.MM.yyyy}: {reason}", actor, now);

        var purchaseReturn = new PurchaseReturn
        {
            PurchaseId = purchase.Id,
            CustomerId = purchase.CustomerId,
            Amount = amount,
            PointsReversed = points,
            PointsShortfall = shortfall,
            Reason = reason,
            OccurredAt = now,
            UserId = actor.Id,
            UserName = actor.Username,
        };

        purchaseReturn.Id = uow.Purchases.InsertReturn(purchaseReturn);

        purchase.ReturnedAmount += amount;
        purchase.PointsReturned += points;

        var fullyReturned = purchase.RemainingAmount == 0;
        if (fullyReturned)
        {
            purchase.IsVoided = true;
            purchase.VoidedAt = now;
            purchase.VoidReason = $"Retur integral: {reason}";
        }

        uow.Purchases.Update(purchase);

        WriteAudit(uow, actor, "PurchaseReturned", "Purchase", purchase.Id,
            $"Retur {amount:0.##} lei din {purchase.NetAmount:0.##} lei, {points} puncte retrase" +
            (shortfall > 0 ? $" (lipsă {shortfall})" : "") +
            (fullyReturned ? ", bon returnat integral" : "") + $". Motiv: {reason}");

        var summary = BuildSummary(uow, purchase.CustomerId)!;
        uow.Commit();

        return OperationResult<ReturnOutcome>.Ok(new ReturnOutcome
        {
            Return = purchaseReturn,
            Purchase = purchase,
            Summary = summary,
            FullyReturned = fullyReturned,
        });
    }

    // ------------------------------------------------------------ Recompense

    /// <summary>
    /// Recompensele care i se pot propune clientului acum, înainte de a ști valoarea
    /// bonului, și cât mai are până la următoarea. Cele blocate din alte motive
    /// (nivel, perioadă) nu apar deloc: casierul nu are ce face cu ele.
    /// </summary>
    public RewardOffer GetRewardOffer(int customerId)
    {
        using var uow = _factory.Create();

        var summary = BuildSummary(uow, customerId);
        if (summary is null)
            return new RewardOffer();

        var rules = LoyaltyRules.Load(uow.Settings);
        var tiers = uow.Tiers.GetAll();
        var now = _clock.Now;

        bool Usable(Reward reward, int points) => PointsCalculator.GetRedemptionBlocker(
            reward, points, decimal.MaxValue, summary.Tier, tiers, rules, now) is null;

        var rewards = uow.Rewards.GetAll()
            .OrderBy(r => r.SortOrder).ThenBy(r => r.PointsCost)
            .ToList();

        // Lipsesc doar punctele dacă, având oricâte, recompensa ar fi permisă.
        var next = rewards
            .Where(r => !Usable(r, summary.PointsBalance) && Usable(r, int.MaxValue))
            .Select(r => (Reward: r,
                Missing: Math.Max(r.PointsCost, rules.MinimumRedeemablePoints) - summary.PointsBalance))
            .OrderBy(x => x.Missing)
            .FirstOrDefault();

        return new RewardOffer
        {
            Available = rewards.Where(r => Usable(r, summary.PointsBalance)).ToList(),
            Next = next.Reward,
            PointsToNext = next.Missing,
        };
    }

    public OperationResult<RedemptionOutcome> RedeemReward(RedeemRequest request, AppUser actor)
    {
        using var uow = _factory.Create();

        var customer = uow.Customers.GetById(request.CustomerId);
        if (customer is null)
            return OperationResult<RedemptionOutcome>.Fail("Clientul nu a fost găsit.");

        if (!customer.IsActive)
            return OperationResult<RedemptionOutcome>.Fail("Clientul este dezactivat.");

        var receipt = string.IsNullOrWhiteSpace(request.ReceiptNumber) ? null : request.ReceiptNumber.Trim();

        var redeemed = Redeem(uow, customer, request.RewardId, request.BasketAmount, receipt,
            LoyaltyRules.Load(uow.Settings), uow.Tiers.GetAll(), actor);

        if (redeemed.Failed)
            return OperationResult<RedemptionOutcome>.Fail(redeemed.Error!);

        var summary = BuildSummary(uow, customer.Id)!;
        uow.Commit();

        return OperationResult<RedemptionOutcome>.Ok(new RedemptionOutcome
        {
            Redemption = redeemed.Value!,
            Summary = summary,
            DiscountValue = redeemed.Value!.DiscountValue,
        });
    }

    /// <summary>
    /// Scade punctele și consemnează recompensa, în tranzacția apelantului. La eșec
    /// apelantul nu confirmă tranzacția, deci nu rămâne nimic scris.
    /// </summary>
    private OperationResult<Redemption> Redeem(
        IUnitOfWork uow, Customer customer, int rewardId, decimal basketAmount, string? receipt,
        LoyaltyRules rules, IReadOnlyList<Tier> tiers, AppUser actor)
    {
        var reward = uow.Rewards.GetById(rewardId);
        if (reward is null)
            return OperationResult<Redemption>.Fail("Recompensa nu a fost găsită.");

        var now = _clock.Now;

        // Punctele expirate se scot din calcul înainte de a verifica soldul,
        // altfel s-ar putea revendica o recompensă cu puncte care nu mai sunt valabile.
        ExpireDueLots(uow, now, customer.Id, actor);

        var summary = BuildSummary(uow, customer.Id)!;

        var blocker = PointsCalculator.GetRedemptionBlocker(
            reward, summary.PointsBalance, basketAmount, summary.Tier, tiers, rules, now);

        if (blocker is not null)
            return OperationResult<Redemption>.Fail(blocker);

        var discount = PointsCalculator.CalculateRewardDiscount(reward, basketAmount);

        if (reward.Kind != RewardKind.FreeProduct && discount <= 0)
            return OperationResult<Redemption>.Fail(
                "Reducerea calculată este zero. Verifică valoarea coșului.");

        var consumed = ConsumeLots(uow, customer.Id, reward.PointsCost);
        var consumedTotal = consumed.Sum(c => c.Points);

        if (consumedTotal < reward.PointsCost)
            return OperationResult<Redemption>.Fail(
                "Soldul de puncte s-a modificat între timp. Reîncearcă operațiunea.");

        var transactionId = uow.Points.InsertTransaction(new PointTransaction
        {
            CustomerId = customer.Id,
            Type = PointTransactionType.Redeemed,
            Points = -reward.PointsCost,
            BalanceAfter = uow.Points.GetBalance(customer.Id),
            OccurredAt = now,
            UserId = actor.Id,
            UserName = actor.Username,
            Note = $"{reward.Name} ({reward.ValueLabel})",
        });

        foreach (var (lot, points) in consumed)
        {
            uow.Points.InsertConsumption(new PointLotConsumption
            {
                PointLotId = lot.Id,
                PointTransactionId = transactionId,
                Points = points,
                OccurredAt = now,
            });
        }

        var redemption = new Redemption
        {
            CustomerId = customer.Id,
            RewardId = reward.Id,
            RewardName = reward.Name,
            Kind = reward.Kind,
            PointsSpent = reward.PointsCost,
            DiscountValue = discount,
            BasketAmount = basketAmount > 0 ? basketAmount : null,
            ReceiptNumber = receipt,
            PointTransactionId = transactionId,
            OccurredAt = now,
            UserId = actor.Id,
            UserName = actor.Username,
        };

        redemption.Id = uow.Redemptions.Insert(redemption);

        WriteAudit(uow, actor, "RewardRedeemed", "Redemption", redemption.Id,
            $"Client {customer.FullName}, {reward.Name}, {reward.PointsCost} puncte, {discount:0.##} lei");

        return OperationResult<Redemption>.Ok(redemption);
    }

    /// <summary>
    /// Anulează o recompensă și restituie punctele în loturile din care fuseseră
    /// luate, cu datele lor originale de expirare. Punctele ale căror loturi au
    /// expirat între timp nu se mai restituie — au fost oricum pierdute.
    /// </summary>
    public OperationResult VoidRedemption(int redemptionId, string reason, AppUser actor)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return OperationResult.Fail("Motivul anulării este obligatoriu.");

        using var uow = _factory.Create();

        var redemption = uow.Redemptions.GetById(redemptionId);
        if (redemption is null)
            return OperationResult.Fail("Recompensa acordată nu a fost găsită.");

        if (redemption.IsVoided)
            return OperationResult.Fail("Recompensa este deja anulată.");

        var now = _clock.Now;

        // Responsabilul poate anula oricând. Casierul își poate anula doar propria
        // acordare, și doar în intervalul stabilit: atât timp cât clientul este
        // încă la casă, este o corectură pe loc, nu o modificare de istoric.
        if (!actor.CanManagePoints)
        {
            var rules = LoyaltyRules.Load(uow.Settings);
            var minutes = (now - redemption.OccurredAt).TotalMinutes;

            if (redemption.UserId != actor.Id)
                return OperationResult.Fail("Poți anula doar recompensele acordate de tine.");

            if (rules.SelfVoidMinutes <= 0)
                return OperationResult.Fail("Anularea unei recompense necesită drepturi de responsabil.");

            if (minutes > rules.SelfVoidMinutes)
            {
                return OperationResult.Fail(
                    $"Au trecut mai mult de {rules.SelfVoidMinutes} minute de la acordare. " +
                    "Anularea trebuie făcută de un responsabil.");
            }

            // Punctele întoarse, cu reducerea rămasă pe bon, ar fi o reducere gratuită.
            if (uow.Points.GetPurchaseOfTransaction(redemption.PointTransactionId) is { } purchaseId &&
                uow.Purchases.GetById(purchaseId) is { IsVoided: false })
            {
                return OperationResult.Fail("Recompensa ține de un bon. Se anulează bonul, nu doar recompensa.");
            }
        }

        var (restored, lost) = RestoreRedemption(uow, redemption, reason.Trim(), actor, now);
        uow.Commit();

        return lost > 0
            ? OperationResult.Fail(
                $"Recompensa a fost anulată și s-au restituit {restored} puncte. " +
                $"Restul de {lost} puncte aveau valabilitatea expirată și nu au putut fi restituite.")
            : OperationResult.Ok();
    }

    /// <summary>Întoarce punctele unei recompense în loturile lor, în tranzacția apelantului.</summary>
    private (int Restored, int Lost) RestoreRedemption(
        IUnitOfWork uow, Redemption redemption, string reason, AppUser actor, DateTime now)
    {
        var restored = 0;
        var lost = 0;

        foreach (var consumption in uow.Points.GetConsumptionsForTransaction(redemption.PointTransactionId))
        {
            var lot = uow.Points.GetLotById(consumption.PointLotId);
            if (lot is null)
            {
                lost += consumption.Points;
                continue;
            }

            if (lot.IsExpired || (lot.ExpiresAt is { } exp && exp <= now))
            {
                lost += consumption.Points;
                continue;
            }

            lot.PointsRemaining += consumption.Points;
            uow.Points.UpdateLot(lot);
            restored += consumption.Points;
        }

        if (restored > 0)
        {
            var note = $"Anulare recompensă „{redemption.RewardName}”: {reason}";
            if (lost > 0)
                note += $" ({lost} puncte nu s-au restituit, valabilitatea lor expirase)";

            uow.Points.InsertTransaction(new PointTransaction
            {
                CustomerId = redemption.CustomerId,
                Type = PointTransactionType.ReversalOfRedemption,
                Points = restored,
                BalanceAfter = uow.Points.GetBalance(redemption.CustomerId),
                RedemptionId = redemption.Id,
                OccurredAt = now,
                UserId = actor.Id,
                UserName = actor.Username,
                Note = note,
            });
        }

        redemption.IsVoided = true;
        redemption.VoidedAt = now;
        redemption.VoidReason = reason;
        uow.Redemptions.Update(redemption);

        WriteAudit(uow, actor, "RedemptionVoided", "Redemption", redemption.Id,
            $"{redemption.RewardName}, {restored} puncte restituite" +
            (lost > 0 ? $", {lost} expirate" : "") + $". Motiv: {reason}");

        return (restored, lost);
    }

    // ----------------------------------------------------- Corecții și bonusuri

    /// <summary>Corecție manuală de puncte, în plus sau în minus, cu motiv obligatoriu.</summary>
    public OperationResult AdjustPoints(int customerId, int points, string note, AppUser actor)
    {
        if (!actor.CanManagePoints)
            return OperationResult.Fail("Corecțiile de puncte necesită drepturi de responsabil.");

        if (points == 0)
            return OperationResult.Fail("Numărul de puncte nu poate fi zero.");

        if (string.IsNullOrWhiteSpace(note))
            return OperationResult.Fail("Motivul corecției este obligatoriu.");

        using var uow = _factory.Create();

        var customer = uow.Customers.GetById(customerId);
        if (customer is null)
            return OperationResult.Fail("Clientul nu a fost găsit.");

        var rules = LoyaltyRules.Load(uow.Settings);
        var now = _clock.Now;

        if (points > 0)
        {
            GrantPoints(uow, customerId, points, PointLotSource.ManualAdjustment,
                PointTransactionType.AdjustmentPlus, now, rules.GetExpiryDate(now), actor, note.Trim());
        }
        else
        {
            var wanted = -points;
            var balance = uow.Points.GetBalance(customerId);
            if (balance < wanted)
                return OperationResult.Fail($"Clientul are doar {balance} puncte, nu se pot scădea {wanted}.");

            var consumed = ConsumeLots(uow, customerId, wanted);

            var transactionId = uow.Points.InsertTransaction(new PointTransaction
            {
                CustomerId = customerId,
                Type = PointTransactionType.AdjustmentMinus,
                Points = -wanted,
                BalanceAfter = uow.Points.GetBalance(customerId),
                OccurredAt = now,
                UserId = actor.Id,
                UserName = actor.Username,
                Note = note.Trim(),
            });

            foreach (var (lot, taken) in consumed)
            {
                uow.Points.InsertConsumption(new PointLotConsumption
                {
                    PointLotId = lot.Id,
                    PointTransactionId = transactionId,
                    Points = taken,
                    OccurredAt = now,
                });
            }
        }

        WriteAudit(uow, actor, "PointsAdjusted", "Customer", customerId,
            $"{(points > 0 ? "+" : "")}{points} puncte pentru {customer.FullName}. Motiv: {note.Trim()}");

        uow.Commit();
        return OperationResult.Ok();
    }

    /// <summary>Acordă bonusul de zi de naștere, dacă este cazul și nu a fost deja acordat anul acesta.</summary>
    public OperationResult<int> GrantBirthdayBonus(int customerId, AppUser actor)
    {
        using var uow = _factory.Create();

        var customer = uow.Customers.GetById(customerId);
        if (customer is null)
            return OperationResult<int>.Fail("Clientul nu a fost găsit.");

        var rules = LoyaltyRules.Load(uow.Settings);
        var now = _clock.Now;

        if (rules.BirthdayBonusPoints <= 0)
            return OperationResult<int>.Fail("Bonusul de zi de naștere este dezactivat în setări.");

        if (customer.BirthDate is null)
            return OperationResult<int>.Fail("Clientul nu are data nașterii completată.");

        if (customer.LastBirthdayBonusYear == now.Year)
            return OperationResult<int>.Fail("Bonusul a fost deja acordat anul acesta.");

        if (!PointsCalculator.IsWithinBirthdayWindow(customer.BirthDate.Value, now, rules.BirthdayWindowDays))
            return OperationResult<int>.Fail(
                $"Bonusul se poate acorda doar în intervalul de {rules.BirthdayWindowDays} zile din jurul aniversării.");

        GrantPoints(uow, customer.Id, rules.BirthdayBonusPoints, PointLotSource.Birthday,
            PointTransactionType.Birthday, now, rules.GetExpiryDate(now), actor, "Bonus de zi de naștere");

        customer.LastBirthdayBonusYear = now.Year;
        uow.Customers.Update(customer);

        WriteAudit(uow, actor, "BirthdayBonusGranted", "Customer", customer.Id,
            $"{rules.BirthdayBonusPoints} puncte pentru {customer.FullName}");

        uow.Commit();
        return OperationResult<int>.Ok(rules.BirthdayBonusPoints);
    }

    /// <summary>
    /// Trece prin toate loturile ajunse la termen și le scoate din sold.
    /// Se rulează la pornirea aplicației; este idempotentă, deci nu strică
    /// nimic dacă se rulează de mai multe ori pe zi.
    /// </summary>
    public int RunExpiry(AppUser? actor = null)
    {
        using var uow = _factory.Create();
        var expired = ExpireDueLots(uow, _clock.Now, customerId: null, actor);

        if (expired > 0)
            uow.Settings.Set(LoyaltyRules.KeyLastExpiryRun, _clock.Now.ToString("O"));

        uow.Commit();
        return expired;
    }

    /// <summary>Clienții care au ziua de naștere în perioada apropiată și încă nu au primit bonusul.</summary>
    public IReadOnlyList<Customer> GetUpcomingBirthdays(int daysAhead = 7)
    {
        using var uow = _factory.Create();
        var rules = LoyaltyRules.Load(uow.Settings);
        var today = _clock.Today;

        return uow.Customers
            .GetBirthdaysBetween(today.AddDays(-rules.BirthdayWindowDays), today.AddDays(daysAhead))
            .Where(c => c.IsActive && c.LastBirthdayBonusYear != today.Year)
            .ToList();
    }

    /// <summary>Definițiile câmpurilor adăugate de magazin pe fișa clientului.</summary>
    public IReadOnlyList<CustomFieldDefinition> GetCustomFields(bool includeInactive = false)
    {
        using var uow = _factory.Create();
        return uow.CustomFields.GetDefinitions(includeInactive);
    }

    /// <summary>Clientul împreună cu valorile câmpurilor proprii, pentru formularul de editare.</summary>
    public Customer? GetCustomer(int customerId)
    {
        using var uow = _factory.Create();

        var customer = uow.Customers.GetById(customerId);
        if (customer is not null)
            LoadCustomValues(uow, customer);

        return customer;
    }

    /// <summary>
    /// Campania care s-ar aplica acum unui bon de valoarea dată, sau null dacă nu
    /// există niciuna. Folosită la casă pentru a arăta punctele înainte de încasare.
    /// </summary>
    public Campaign? GetActiveCampaign(decimal netAmount)
    {
        using var uow = _factory.Create();

        return uow.Campaigns.GetRunningOn(_clock.Now)
            .Where(c => c.AppliesTo(_clock.Now, netAmount))
            .OrderByDescending(c => c.Multiplier)
            .FirstOrDefault();
    }

    public IReadOnlyList<Campaign> GetCampaigns()
    {
        using var uow = _factory.Create();
        return uow.Campaigns.GetAll();
    }

    // ---------------------------------------------------------------- Interne

    /// <summary>
    /// Creează un lot nou și linia de registru corespunzătoare. Toate căile prin
    /// care se acordă puncte trec pe aici, ca istoricul să arate la fel indiferent
    /// dacă punctele vin dintr-o vânzare, dintr-un bonus sau dintr-o corecție.
    /// </summary>
    private static void GrantPoints(
        IUnitOfWork uow,
        int customerId,
        int points,
        PointLotSource source,
        PointTransactionType type,
        DateTime at,
        DateTime? expiresAt,
        AppUser actor,
        string note,
        int? purchaseId = null)
    {
        if (points <= 0)
            return;

        var lot = new PointLot
        {
            CustomerId = customerId,
            Source = source,
            PurchaseId = purchaseId,
            PointsOriginal = points,
            PointsRemaining = points,
            EarnedAt = at,
            ExpiresAt = expiresAt,
        };

        lot.Id = uow.Points.InsertLot(lot);

        uow.Points.InsertTransaction(new PointTransaction
        {
            CustomerId = customerId,
            Type = type,
            Points = points,
            BalanceAfter = uow.Points.GetBalance(customerId),
            PointLotId = lot.Id,
            PurchaseId = purchaseId,
            OccurredAt = at,
            UserId = actor.Id,
            UserName = actor.Username,
            Note = note,
        });
    }

    /// <summary>
    /// Retrage punctele unei vânzări, la anulare sau la retur. Întâi din loturile
    /// generate chiar de vânzare, apoi din celelalte loturi deschise, în ordinea
    /// expirării. Ce nu se mai găsește în sold nu se retrage: soldul nu devine
    /// negativ. Întoarce câte puncte au lipsit.
    /// </summary>
    private static int RetractPurchasePoints(
        IUnitOfWork uow,
        Purchase purchase,
        int points,
        PointTransactionType type,
        string note,
        AppUser actor,
        DateTime at)
    {
        if (points <= 0)
            return 0;

        var ownLots = uow.Points.GetLotsForPurchase(purchase.Id);
        var ownIds = ownLots.Select(l => l.Id).ToHashSet();
        var candidates = ownLots.Concat(uow.Points.GetOpenLots(purchase.CustomerId).Where(l => !ownIds.Contains(l.Id)));

        var consumed = new List<(PointLot Lot, int Points)>();
        var remaining = points;

        foreach (var lot in candidates)
        {
            if (remaining <= 0) break;
            var take = Math.Min(lot.PointsRemaining, remaining);
            if (take <= 0) continue;

            lot.PointsRemaining -= take;
            uow.Points.UpdateLot(lot);
            consumed.Add((lot, take));
            remaining -= take;
        }

        var reversed = points - remaining;
        if (reversed <= 0)
            return remaining;

        if (remaining > 0)
            note += $" (nu s-au putut retrage {remaining} puncte, deja consumate)";

        var transactionId = uow.Points.InsertTransaction(new PointTransaction
        {
            CustomerId = purchase.CustomerId,
            Type = type,
            Points = -reversed,
            BalanceAfter = uow.Points.GetBalance(purchase.CustomerId),
            PurchaseId = purchase.Id,
            OccurredAt = at,
            UserId = actor.Id,
            UserName = actor.Username,
            Note = note,
        });

        foreach (var (lot, taken) in consumed)
        {
            uow.Points.InsertConsumption(new PointLotConsumption
            {
                PointLotId = lot.Id,
                PointTransactionId = transactionId,
                Points = taken,
                OccurredAt = at,
            });
        }

        return remaining;
    }

    /// <summary>
    /// Ia punctele cerute din loturile deschise, în ordinea expirării: primele
    /// consumate sunt cele care expiră cel mai devreme, ca ele să nu se piardă.
    /// Întoarce ce s-a luat din fiecare lot, pentru evidența consumului.
    /// </summary>
    private static List<(PointLot Lot, int Points)> ConsumeLots(IUnitOfWork uow, int customerId, int points)
    {
        var result = new List<(PointLot, int)>();
        var remaining = points;

        foreach (var lot in uow.Points.GetOpenLots(customerId))
        {
            if (remaining <= 0)
                break;

            var take = Math.Min(lot.PointsRemaining, remaining);
            if (take <= 0)
                continue;

            lot.PointsRemaining -= take;
            uow.Points.UpdateLot(lot);

            result.Add((lot, take));
            remaining -= take;
        }

        return result;
    }

    /// <summary>Scoate din sold loturile ajunse la termen. Întoarce câte puncte s-au pierdut.</summary>
    private static int ExpireDueLots(IUnitOfWork uow, DateTime asOf, int? customerId, AppUser? actor)
    {
        var total = 0;

        foreach (var lot in uow.Points.GetLotsToExpire(asOf, customerId))
        {
            var lost = lot.PointsRemaining;
            if (lost <= 0)
            {
                lot.IsExpired = true;
                uow.Points.UpdateLot(lot);
                continue;
            }

            lot.PointsRemaining = 0;
            lot.IsExpired = true;
            uow.Points.UpdateLot(lot);

            uow.Points.InsertTransaction(new PointTransaction
            {
                CustomerId = lot.CustomerId,
                Type = PointTransactionType.Expired,
                Points = -lost,
                BalanceAfter = uow.Points.GetBalance(lot.CustomerId),
                PointLotId = lot.Id,
                OccurredAt = asOf,
                UserId = actor?.Id,
                UserName = actor?.Username,
                Note = $"Puncte acordate pe {lot.EarnedAt:dd.MM.yyyy}, expirate pe {lot.ExpiresAt:dd.MM.yyyy}",
            });

            total += lost;
        }

        return total;
    }

    /// <summary>
    /// Valoarea pe care se compară pragurile de nivel, în unitatea aleasă de magazin:
    /// lei cheltuiți, puncte acumulate sau număr de cumpărături.
    /// </summary>
    private static decimal GetQualifyingValue(
        IUnitOfWork uow, int customerId, LoyaltyRules rules, DateTime asOf)
    {
        var since = rules.GetQualifyingPeriodStart(asOf);

        return rules.TierBasis switch
        {
            TierBasis.PointsEarned => uow.Points.GetPointsEarnedSince(customerId, since),
            TierBasis.PurchaseCount => uow.Purchases.GetPurchaseCountSince(customerId, since),
            _ => uow.Purchases.GetNetSpendSince(customerId, since),
        };
    }

    /// <summary>Nivelul clientului, după baza de calcul configurată.</summary>
    private static Tier ResolveTier(
        IUnitOfWork uow, int customerId, LoyaltyRules rules, IReadOnlyList<Tier> tiers, DateTime asOf) =>
        PointsCalculator.DetermineTier(GetQualifyingValue(uow, customerId, rules, asOf), tiers);

    private CustomerSummary? BuildSummary(IUnitOfWork uow, int customerId)
    {
        var customer = uow.Customers.GetById(customerId);
        if (customer is null)
            return null;

        LoadCustomValues(uow, customer);

        var rules = LoyaltyRules.Load(uow.Settings);
        var tiers = uow.Tiers.GetAll();
        var now = _clock.Now;

        var qualifying = GetQualifyingValue(uow, customerId, rules, now);
        var tier = PointsCalculator.DetermineTier(qualifying, tiers);
        var next = PointsCalculator.GetNextTier(tier, tiers);

        return new CustomerSummary
        {
            Customer = customer,
            PointsBalance = uow.Points.GetBalance(customerId),
            Tier = tier,
            NextTier = next,
            QualifyingValue = qualifying,
            ValueToNextTier = next is null ? 0m : Math.Max(0m, next.Threshold - qualifying),
            LifetimeSpend = uow.Purchases.GetLifetimeSpend(customerId),
            PurchaseCount = uow.Purchases.GetPurchaseCount(customerId),
            LastPurchaseAt = uow.Purchases.GetLastPurchaseDate(customerId),
            PointsExpiringSoon = rules.PointsValidityMonths > 0
                ? uow.Points.GetPointsExpiringBefore(customerId, now.Date.AddDays(rules.ExpiryWarningDays + 1))
                : 0,
            NextExpiryAt = uow.Points.GetNextExpiryDate(customerId),
        };
    }

    /// <summary>Umple valorile câmpurilor proprii pe obiectul clientului.</summary>
    private static void LoadCustomValues(IUnitOfWork uow, Customer customer)
    {
        customer.CustomValues.Clear();

        foreach (var (fieldId, value) in uow.CustomFields.GetValues(customer.Id))
            customer.CustomValues[fieldId] = value;
    }

    /// <summary>
    /// Verifică valorile câmpurilor definite de magazin. Câmpurile inactive sunt
    /// ignorate: o valoare veche rămasă pe un câmp scos din uz nu trebuie să
    /// împiedice salvarea clientului.
    /// </summary>
    private static string? ValidateCustomValues(IUnitOfWork uow, Customer customer)
    {
        foreach (var definition in uow.CustomFields.GetDefinitions())
        {
            customer.CustomValues.TryGetValue(definition.Id, out var value);

            var error = definition.Validate(value);
            if (error is not null)
                return error;
        }

        return null;
    }

    private void WriteAudit(
        IUnitOfWork uow, AppUser? actor, string action, string? entityType, int? entityId, string? details)
    {
        uow.Audit.Insert(new AuditEntry
        {
            OccurredAt = _clock.Now,
            UserId = actor?.Id,
            UserName = actor?.Username,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details,
        });
    }

    /// <summary>
    /// Următorul cod intern de client liber: un prefix
    /// opțional și un număr cu un anumit număr de cifre. Codurile rămân consecutive,
    /// ca să poată fi tipărite ca serie de coduri de bare.
    /// </summary>
    private static string NextCardCode(IUnitOfWork uow, LoyaltyRules rules)
    {
        var digits = Math.Clamp(rules.CardCodeDigits, 3, 12);
        var prefix = rules.CardCodePrefix ?? string.Empty;

        // Prima valoare are toate cifrele ocupate: un cod de 6 cifre pornește de la
        // 100000, ca să nu existe coduri mai scurte decât restul.
        var floor = (long)Math.Pow(10, digits - 1);
        var next = Math.Max(uow.Customers.GetMaxNumericCardCode(digits) + 1, floor);

        var format = new string('0', digits);
        var code = prefix + next.ToString(format);

        // În cazul improbabil în care codul generat există deja (import manual),
        // se caută mai departe până la unul liber.
        while (uow.Customers.CardCodeExists(code))
        {
            next++;
            code = prefix + next.ToString(format);
        }

        return code;
    }

    private static string? ValidateCustomer(Customer customer)
    {
        if (string.IsNullOrWhiteSpace(customer.LastName))
            return "Numele este obligatoriu.";

        if (string.IsNullOrWhiteSpace(customer.FirstName))
            return "Prenumele este obligatoriu.";

        var phone = NormalizePhoneOrNull(customer.Phone);
        if (phone is not null && (phone.Length < 6 || phone.Length > 15))
            return "Numărul de telefon nu pare valid.";

        if (!string.IsNullOrWhiteSpace(customer.Email) &&
            (!customer.Email.Contains('@') || customer.Email.Trim().Length < 5))
            return "Adresa de e-mail nu pare validă.";

        if (customer.BirthDate is { } birth)
        {
            if (birth > DateTime.Today)
                return "Data nașterii nu poate fi în viitor.";
            if (birth < DateTime.Today.AddYears(-120))
                return "Data nașterii nu pare validă.";
        }

        return null;
    }

    /// <summary>Păstrează doar cifrele, ca „0722 123 456” și „0722123456” să fie același număr.</summary>
    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return string.Empty;

        var sb = new StringBuilder(phone.Length);
        foreach (var c in phone)
        {
            if (char.IsDigit(c))
                sb.Append(c);
        }

        return sb.ToString();
    }

    private static string? NormalizePhoneOrNull(string? phone)
    {
        var normalized = NormalizePhone(phone);
        return normalized.Length == 0 ? null : normalized;
    }

    private static string DescribeRuleChanges(LoyaltyRules before, LoyaltyRules after)
    {
        var changes = new List<string>();

        void Compare(string label, object oldValue, object newValue)
        {
            if (!Equals(oldValue, newValue))
                changes.Add($"{label}: {oldValue} → {newValue}");
        }

        Compare("Lei/punct", before.LeiPerPoint, after.LeiPerPoint);
        Compare("Prag minim bon", before.MinPurchaseForPoints, after.MinPurchaseForPoints);
        Compare("Valoare punct", before.PointValueLei, after.PointValueLei);
        Compare("Prag revendicare", before.MinimumRedeemablePoints, after.MinimumRedeemablePoints);
        Compare("Casierul își anulează ultimul bon (minute)", before.SelfVoidMinutes, after.SelfVoidMinutes);
        Compare("Valabilitate puncte", before.PointsValidityMonths, after.PointsValidityMonths);
        Compare("Avertizare expirare", before.ExpiryWarningDays, after.ExpiryWarningDays);
        Compare("Bonus înscriere", before.WelcomeBonusPoints, after.WelcomeBonusPoints);
        Compare("Bonus aniversare", before.BirthdayBonusPoints, after.BirthdayBonusPoints);
        Compare("Fereastră aniversare", before.BirthdayWindowDays, after.BirthdayWindowDays);
        Compare("Perioadă calificare", before.QualifyingPeriodMonths, after.QualifyingPeriodMonths);
        Compare("Număr bon la casă", before.AskReceiptNumber ? "da" : "nu", after.AskReceiptNumber ? "da" : "nu");
        Compare("Nume magazin", before.StoreName, after.StoreName);
        Compare("Nume program", before.ProgramName, after.ProgramName);

        return changes.Count == 0 ? "Fără modificări efective." : string.Join("; ", changes);
    }

    private static string DescribeCustomerChanges(Customer before, Customer after)
    {
        var changes = new List<string>();

        void Compare(string label, object? oldValue, object? newValue)
        {
            var o = oldValue?.ToString() ?? "-";
            var n = newValue?.ToString() ?? "-";
            if (o != n)
                changes.Add($"{label}: {o} → {n}");
        }

        Compare("Nume", before.LastName, after.LastName);
        Compare("Prenume", before.FirstName, after.FirstName);
        Compare("Telefon", before.Phone, after.Phone);
        Compare("E-mail", before.Email, after.Email);
        Compare("Cod client", before.CardCode, after.CardCode);
        Compare("Data nașterii", before.BirthDate?.ToString("dd.MM.yyyy"), after.BirthDate?.ToString("dd.MM.yyyy"));
        Compare("Activ", before.IsActive, after.IsActive);
        Compare("Acord marketing", before.MarketingConsent, after.MarketingConsent);

        return changes.Count == 0 ? "Fără modificări efective." : string.Join("; ", changes);
    }
}
