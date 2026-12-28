using System.Collections.ObjectModel;
using System.Windows.Input;
using Fidelizare.App.Infrastructure;
using Fidelizare.Core.Abstractions;
using Fidelizare.Core.Model;
using Fidelizare.Core.Services;

namespace Fidelizare.App.ViewModels;

/// <summary>Întrebarea la care s-a ajuns cu clientul din fața casei.</summary>
public enum PosStep
{
    /// <summary>„Aveți cont la noi?”</summary>
    Identify,

    /// <summary>„Vă facem unul acum.”</summary>
    Enroll,

    /// <summary>„Vreți să folosiți punctele?” și bonul.</summary>
    Sale,
}

/// <summary>Felul mesajului afișat după o operațiune, care îi dă și culoarea.</summary>
public enum StatusKind
{
    None,
    Success,
    Warning,
    Error,
}

/// <summary>O variantă din care alege clientul: o recompensă sau „Nu acum”.</summary>
public sealed class RewardChoice(Reward? reward) : ViewModelBase
{
    private bool _isSelected = reward is null;

    /// <summary>Null pentru „Nu acum”.</summary>
    public Reward? Reward { get; } = reward;

    public string Title => Reward?.Name ?? "Nu acum";

    public string? Detail => Reward is null
        ? null
        : PointsText.Of(Reward.PointsCost) +
          (Reward.MinPurchaseAmount > 0 ? $", bon de cel puțin {Reward.MinPurchaseAmount:0.##} lei" : string.Empty);

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value) && value)
                Selected?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? Selected;
}

/// <summary>
/// Ecranul de casă. Urmează conversația cu clientul, câte o întrebare pe rând:
/// are cont? dacă da, folosește punctele? cât e bonul? Dacă nu are, i se face unul și
/// se continuă de acolo. După vânzare, ecranul revine singur la prima
/// întrebare, ca bonul următor să nu ajungă la clientul de dinainte.
/// </summary>
public sealed class PosViewModel : ViewModelBase
{
    private readonly LoyaltyService _loyalty;
    private readonly AppServices _services;

    private PosStep _step = PosStep.Identify;
    private string _searchText = string.Empty;
    private string _notFoundText = string.Empty;
    private CustomerSummary? _summary;
    private RewardOffer _offer = new();
    private string _grossAmount = string.Empty;
    private string _receiptNumber = string.Empty;
    private string _statusTitle = string.Empty;
    private string _statusDetail = string.Empty;
    private StatusKind _statusKind = StatusKind.None;

    private string _newLastName = string.Empty;
    private string _newFirstName = string.Empty;
    private string _newContact = string.Empty;
    private bool _newConsent;
    private ExistingCustomer? _existing;
    private UndoableSale? _undoable;

    /// <summary>
    /// Campania care s-ar aplica bonului curent. Se recalculează la schimbarea
    /// sumei, nu la fiecare citire: proprietățile sunt citite de interfață de
    /// zeci de ori, iar fiecare verificare înseamnă o interogare în baza de date.
    /// </summary>
    private Campaign? _campaign;

    /// <summary>
    /// Adevarat cat timp singurul cont din program este cel de administrator.
    /// Atunci jurnalul de audit nu poate distinge intre persoane, iar avertismentul
    /// ramane pe ecran pana cand se creeaza primul cont de lucru.
    /// </summary>
    private bool _onlyAdminAccount;

    public PosViewModel()
    {
        _services = AppServices.Current;
        _loyalty = _services.Loyalty;

        Rules = _loyalty.GetRules();
        RefreshAccountHint();

        SearchCommand = new RelayCommand(Search);
        StartEnrollCommand = new RelayCommand(StartEnroll);
        RestartCommand = new RelayCommand(Restart);
        SelectCustomerCommand = new RelayCommand(p => SelectCustomer(p as Customer));
        UseExistingCommand = new RelayCommand(() => SelectCustomer(_existing?.Customer));
        RecordSaleCommand = new RelayCommand(RecordSale, () => Summary is { Customer.IsActive: true });
        BirthdayBonusCommand = new RelayCommand(GrantBirthdayBonus, () => BirthdayBonusAvailable);
        UndoCommand = new RelayCommand(UndoLastSale);

        RefreshUndoable();
    }

    /// <summary>Anunță ecranul că s-a trecut la altă întrebare, ca să mute cursorul.</summary>
    public event EventHandler? StepChanged;

    public LoyaltyRules Rules { get; private set; }

    public ObservableCollection<Customer> SearchResults { get; } = [];

    public ObservableCollection<RewardChoice> RewardChoices { get; } = [];

    public ICommand SearchCommand { get; }
    public ICommand StartEnrollCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand SelectCustomerCommand { get; }
    public ICommand UseExistingCommand { get; }
    public ICommand RecordSaleCommand { get; }
    public ICommand BirthdayBonusCommand { get; }
    public ICommand UndoCommand { get; }

    // ------------------------------------------------------------------ Pasul

    public PosStep Step
    {
        get => _step;
        private set
        {
            _step = value;

            if (value == PosStep.Identify)
                RefreshUndoable();

            OnPropertyChanged(nameof(Step), nameof(IsIdentify), nameof(IsEnroll), nameof(IsSale));
            StepChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsIdentify => Step == PosStep.Identify;
    public bool IsEnroll => Step == PosStep.Enroll;
    public bool IsSale => Step == PosStep.Sale;

    public bool ShowSingleAccountHint => _onlyAdminAccount;

    // ------------------------------------------------- 1. „Aveți cont la noi?”

    public string SearchText
    {
        get => _searchText;
        set => SetProperty(ref _searchText, value);
    }

    /// <summary>Ce s-a căutat fără rezultat. Gol dacă nu e cazul.</summary>
    public string NotFoundText
    {
        get => _notFoundText;
        private set => SetProperty(ref _notFoundText, value);
    }

    public bool ShowResultList => SearchResults.Count > 1;

    public void Search()
    {
        var text = SearchText.Trim();

        // Un Enter în plus nu trebuie să șteargă mesajul despre vânzarea abia făcută.
        if (text.Length == 0)
            return;

        SearchResults.Clear();
        NotFoundText = string.Empty;
        ClearStatus();

        // Întâi identificarea exactă: telefon sau e-mail tastat complet.
        if (_loyalty.FindExact(text) is { } exact)
        {
            SelectCustomer(exact);
            return;
        }

        var matches = _loyalty.SearchCustomers(new CustomerQuery { SearchText = text, Take = 25 });

        if (matches.Count == 1)
        {
            SelectCustomer(matches[0]);
            return;
        }

        foreach (var match in matches)
            SearchResults.Add(match);

        if (matches.Count == 0)
            NotFoundText = $"Nu am găsit „{text}”. Îi facem cont?";

        OnPropertyChanged(nameof(ShowResultList));
    }

    /// <summary>Înapoi la prima întrebare, fără nimic rămas de la clientul de dinainte.</summary>
    public void Restart()
    {
        ClearStatus();
        ResetToIdentify();
    }

    private void ResetToIdentify()
    {
        Summary = null;
        _offer = new RewardOffer();
        SetExisting(null);

        SearchText = string.Empty;
        NotFoundText = string.Empty;
        GrossAmount = string.Empty;
        ReceiptNumber = string.Empty;
        SearchResults.Clear();
        RewardChoices.Clear();

        OnPropertyChanged(nameof(ShowResultList));
        Step = PosStep.Identify;
    }

    // --------------------------------------------------------- „Am greșit”

    /// <summary>Ultima operațiune a casierului, cât timp o mai poate anula singur. Gol altfel.</summary>
    public string UndoLabel => _undoable switch
    {
        null => string.Empty,
        { Purchase: { } purchase } =>
            $"Ultimul bon: {_undoable.Customer.FullName}, {purchase.NetAmount:N2} lei, la {purchase.OccurredAt:HH:mm}.",
        _ => $"Ultimul produs dat: {_undoable.Redemption!.RewardName}, {_undoable.Customer.FullName}, " +
             $"la {_undoable.OccurredAt:HH:mm}.",
    };

    /// <summary>Reia ultima operațiune. Se cheamă și periodic, fiindcă dreptul expiră după câteva minute.</summary>
    public void RefreshUndoable()
    {
        _undoable = _loyalty.GetUndoableSale(_services.RequireUser);
        OnPropertyChanged(nameof(UndoLabel));
    }

    /// <summary>
    /// Anulează ultimul bon și îl aduce înapoi pe ecran, cu aceeași sumă și aceeași
    /// reducere: de obicei e greșită o singură cifră, nu tot.
    /// </summary>
    private void UndoLastSale()
    {
        if (_undoable is not { } undoable)
            return;

        var question = undoable.Purchase is { } purchase
            ? $"Anulezi bonul de {purchase.NetAmount:N2} lei al clientului {undoable.Customer.FullName}?\n\n" +
              "Punctele revin la cât erau înainte de bon. Apoi îl poți înregistra corect."
            : $"Anulezi „{undoable.Redemption!.RewardName}”, dat clientului {undoable.Customer.FullName}?\n\n" +
              "Punctele se întorc la client. Cere înapoi produsul.";

        if (!Dialogs.Confirm(question))
            return;

        var result = _loyalty.UndoSale(undoable, _services.RequireUser);

        if (result.Failed)
        {
            RefreshUndoable();
            SetStatus(StatusKind.Error, result.Error!);
            return;
        }

        SelectCustomer(undoable.Customer);

        if (undoable.Purchase is null)
        {
            SetStatus(StatusKind.Success, "Produsul a fost anulat.",
                $"{ShortName} are din nou {PointsText.Of(PointsBalance)}.");
            return;
        }

        if (RewardChoices.FirstOrDefault(c => c.Reward is not null && c.Reward.Id == undoable.Redemption?.RewardId) is { } used)
            used.IsSelected = true;

        GrossAmount = AmountParser.Format(undoable.Purchase.GrossAmount);
        ReceiptNumber = undoable.Purchase.ReceiptNumber ?? string.Empty;

        SetStatus(StatusKind.Warning, "Bonul a fost anulat. Corectează-l și înregistrează din nou.",
            "Dacă bonul fiscal a fost deja scos, corectează-l și pe casa de marcat. Dacă era alt client, apasă „Alt client”.");
    }

    // ------------------------------------------------------- 2. Client nou

    public string NewLastName
    {
        get => _newLastName;
        set => SetProperty(ref _newLastName, value);
    }

    public string NewFirstName
    {
        get => _newFirstName;
        set => SetProperty(ref _newFirstName, value);
    }

    /// <summary>Telefonul sau e-mailul, într-un singur câmp: programul le deosebește singur.</summary>
    public string NewContact
    {
        get => _newContact;
        set
        {
            if (SetProperty(ref _newContact, value))
                SetExisting(null);
        }
    }

    public bool NewConsent
    {
        get => _newConsent;
        set => SetProperty(ref _newConsent, value);
    }

    public string WelcomeLabel => Rules.WelcomeBonusPoints > 0
        ? $"La înscriere primește {PointsText.Of(Rules.WelcomeBonusPoints)}."
        : string.Empty;

    /// <summary>Avertismentul că telefonul sau e-mailul e deja al altui client.</summary>
    public string ExistingText => _existing is null
        ? string.Empty
        : _existing.SamePhone
            ? $"{_existing.Customer.FullName} are deja cont cu acest telefon."
            : $"{_existing.Customer.FullName} are deja cont cu acest e-mail.";

    /// <summary>E-mailul poate fi al familiei, deci contul nou rămâne posibil. Telefonul e unic.</summary>
    public bool CanEnrollAnyway => _existing is { SamePhone: false };

    private void StartEnroll()
    {
        var draft = CustomerDraft.FromSearch(SearchText);

        ClearStatus();
        NewLastName = draft.LastName;
        NewFirstName = draft.FirstName;
        NewContact = draft.Contact;
        NewConsent = false;
        SetExisting(null);

        Step = PosStep.Enroll;
    }

    /// <summary>Datele scrise până acum, pentru formularul complet.</summary>
    public Customer BuildNewCustomer(IReadOnlyDictionary<int, string?> customValues)
    {
        CustomerDraft.ParseContact(NewContact, out var phone, out var email);

        var customer = new Customer
        {
            LastName = NewLastName.Trim(),
            FirstName = NewFirstName.Trim(),
            Phone = phone,
            Email = email,
            MarketingConsent = NewConsent,
        };

        foreach (var (fieldId, value) in customValues)
            customer.CustomValues[fieldId] = value;

        return customer;
    }

    /// <param name="customValues">Câmpurile obligatorii ale magazinului.</param>
    /// <param name="allowSameEmail">Casierul a confirmat că e altă persoană cu același e-mail.</param>
    public void Enroll(IReadOnlyDictionary<int, string?> customValues, bool allowSameEmail)
    {
        ClearStatus();
        SetExisting(null);

        if (string.IsNullOrWhiteSpace(NewLastName) || string.IsNullOrWhiteSpace(NewFirstName))
        {
            SetStatus(StatusKind.Error, "Completează numele și prenumele.");
            return;
        }

        if (CustomerDraft.ParseContact(NewContact, out var phone, out var email) is { } contactError)
        {
            SetStatus(StatusKind.Error, contactError);
            return;
        }

        if (_loyalty.FindExisting(phone, email) is { } existing && (existing.SamePhone || !allowSameEmail))
        {
            SetExisting(existing);
            return;
        }

        var result = _loyalty.EnrollAtCounter(BuildNewCustomer(customValues), _services.RequireUser);

        if (result.Failed)
        {
            SetStatus(StatusKind.Error, result.Error!);
            return;
        }

        ContinueWithNewCustomer(result.Value!);
    }

    /// <summary>Clientul abia înscris continuă cu bonul lui.</summary>
    public void ContinueWithNewCustomer(Customer customer)
    {
        SelectCustomer(customer);

        SetStatus(StatusKind.Success, "Contul este gata.", PointsBalance > 0
            ? $"{ShortName} are deja {PointsText.Of(PointsBalance)}."
            : string.Empty);
    }

    private void SetExisting(ExistingCustomer? existing)
    {
        _existing = existing;
        OnPropertyChanged(nameof(ExistingText), nameof(CanEnrollAnyway));
    }

    // ---------------------------------------------------- 3. Clientul și bonul

    public CustomerSummary? Summary
    {
        get => _summary;
        private set
        {
            if (!SetProperty(ref _summary, value))
                return;

            OnPropertyChanged(
                nameof(CustomerName), nameof(CustomerDetails), nameof(PointsBalance), nameof(PointsCaption),
                nameof(ExpiryWarning), nameof(BirthdayBonusAvailable), nameof(InactiveText));
        }
    }

    public string CustomerName => Summary?.Customer.FullName ?? string.Empty;

    /// <summary>Prenumele, pentru mesajele pe care casierul le citește clientului.</summary>
    private string ShortName => Summary?.Customer.FirstName is { Length: > 0 } first ? first : "Clientul";

    /// <summary>Atât cât să se verifice că e persoana potrivită.</summary>
    public string CustomerDetails
    {
        get
        {
            if (Summary is null)
                return string.Empty;

            var customer = Summary.Customer;
            var parts = new List<string>();

            if (!string.IsNullOrWhiteSpace(customer.Phone))
                parts.Add(FormatPhone(customer.Phone));

            if (!string.IsNullOrWhiteSpace(customer.Email))
                parts.Add(customer.Email);

            parts.Add($"nivel {Summary.Tier.Name}");
            return string.Join("  ·  ", parts);
        }
    }

    public int PointsBalance => Summary?.PointsBalance ?? 0;

    /// <summary>Cuvântul de lângă numărul mare: „puncte” sau „de puncte”, după cum se spune.</summary>
    public string PointsCaption => PointsText.Of(PointsBalance)[PointsBalance.ToString().Length..].Trim();

    public string InactiveText => Summary is { Customer.IsActive: false }
        ? "Contul acesta este dezactivat. Cheamă responsabilul."
        : string.Empty;

    public string ExpiryWarning => Summary switch
    {
        { PointsExpiringSoon: > 0, NextExpiryAt: { } date } =>
            $"{PointsText.Of(Summary.PointsExpiringSoon)} expiră pe {date:dd.MM.yyyy}. Merită folosite acum.",
        { PointsExpiringSoon: > 0 } => $"{PointsText.Of(Summary.PointsExpiringSoon)} expiră în curând.",
        _ => string.Empty,
    };

    public bool BirthdayBonusAvailable =>
        Summary is { Customer.IsActive: true } &&
        PointsCalculator.IsBirthdayBonusDue(Summary.Customer, Rules, _services.Clock.Now);

    public string BirthdayLabel => $"E perioada zilei de naștere: {PointsText.Of(Rules.BirthdayBonusPoints)} cadou.";

    /// <summary>Întrebarea despre puncte apare doar dacă există ce să folosească.</summary>
    public bool HasRewards => RewardChoices.Count > 0;

    /// <summary>Cât mai are până la următoarea recompensă, într-un singur rând.</summary>
    public string NextRewardLabel => _offer.Next is null
        ? string.Empty
        : $"Mai are nevoie de {PointsText.Of(_offer.PointsToNext)} pentru „{_offer.Next.Name}”.";

    private Reward? SelectedReward => RewardChoices.FirstOrDefault(c => c.IsSelected)?.Reward;

    public string GrossAmount
    {
        get => _grossAmount;
        set
        {
            if (SetProperty(ref _grossAmount, value))
                RefreshPreview();
        }
    }

    public bool AskReceiptNumber => Rules.AskReceiptNumber;

    public string ReceiptNumber
    {
        get => _receiptNumber;
        set => SetProperty(ref _receiptNumber, value);
    }

    private decimal Gross => AmountParser.ParseOrZero(GrossAmount);

    /// <summary>Bonul nu ajunge la minimul cerut de recompensa aleasă.</summary>
    private bool BelowRewardMinimum => SelectedReward is { } reward && Gross > 0 && Gross < reward.MinPurchaseAmount;

    private decimal RewardDiscount =>
        SelectedReward is { Kind: not RewardKind.FreeProduct } reward && !BelowRewardMinimum
            ? PointsCalculator.CalculateRewardDiscount(reward, Gross)
            : 0m;

    private decimal Net => Math.Max(0m, Gross - RewardDiscount);

    public string NetPreview => Gross <= 0 ? "—" : $"{Net:N2} lei";

    /// <summary>Ce are de făcut casierul cu recompensa aleasă, înainte să înregistreze.</summary>
    public string RewardReminder => SelectedReward switch
    {
        null => string.Empty,
        { } reward when BelowRewardMinimum =>
            $"„{reward.Name}” se poate folosi la un bon de cel puțin {reward.MinPurchaseAmount:0.##} lei.",
        { Kind: RewardKind.FreeProduct } reward => $"Predă clientului: {reward.Name}.",
        _ => RewardDiscount > 0
            ? $"Trece reducerea de {RewardDiscount:N2} lei și pe casa de marcat."
            : string.Empty,
    };

    /// <summary>Câte puncte va primi clientul, calculat înainte de a apăsa butonul.</summary>
    public string PointsPreview
    {
        get
        {
            if (Summary is null || Gross <= 0)
                return string.Empty;

            var points = PointsCalculator.PointsForPurchase(
                Net, Summary.Tier.EarnMultiplier * (_campaign?.Multiplier ?? 1m), Rules);

            return $"Primește {PointsText.Of(points)}" + (_campaign is null ? "." : $", cu „{_campaign.Name}”.");
        }
    }

    public string RecordLabel => SelectedReward is { Kind: RewardKind.FreeProduct } && Gross <= 0
        ? "Dă doar produsul"
        : "Înregistrează";

    // ---------------------------------------------------------------- Mesaje

    public string StatusTitle
    {
        get => _statusTitle;
        private set => SetProperty(ref _statusTitle, value);
    }

    public string StatusDetail
    {
        get => _statusDetail;
        private set => SetProperty(ref _statusDetail, value);
    }

    public StatusKind StatusKind
    {
        get => _statusKind;
        private set => SetProperty(ref _statusKind, value);
    }

    // --------------------------------------------------------------- Acțiuni

    public void SelectCustomer(Customer? customer)
    {
        if (customer is null || _loyalty.GetSummary(customer.Id) is not { } summary)
            return;

        // Se pornește mereu de la zero: nicio sumă sau reducere de la alt client.
        ResetToIdentify();
        ClearStatus();

        Summary = summary;
        RefreshOffer();
        RefreshPreview();

        Step = PosStep.Sale;
    }

    /// <summary>Reîncarcă soldul și ce poate folosi clientul, păstrând ce s-a completat deja.</summary>
    public void ReloadCustomer()
    {
        if (Summary is null)
            return;

        Summary = _loyalty.GetSummary(Summary.Customer.Id);

        if (Summary is null)
        {
            Restart();
            return;
        }

        RefreshOffer();
        RefreshPreview();
    }

    private void RecordSale()
    {
        if (Summary is null)
            return;

        ClearStatus();

        if (Gross <= 0)
        {
            if (SelectedReward is { Kind: RewardKind.FreeProduct } gift)
                GiveProductOnly(gift);
            else
                SetStatus(StatusKind.Error, "Scrie totalul bonului.");

            return;
        }

        var result = _loyalty.RecordPurchase(new PurchaseRequest
        {
            CustomerId = Summary.Customer.Id,
            GrossAmount = Gross,
            RewardId = SelectedReward?.Id,
            ReceiptNumber = AskReceiptNumber ? ReceiptNumber : null,
        }, _services.RequireUser);

        if (result.Failed)
        {
            SetStatus(StatusKind.Error, result.Error!);
            ReloadCustomer();
            return;
        }

        var outcome = result.Value!;
        var details = new List<string> { $"De încasat: {outcome.Purchase.NetAmount:N2} lei." };

        if (outcome.Redemption is { Kind: RewardKind.FreeProduct } product)
            details.Add($"Predă clientului: {product.RewardName}.");
        else if (outcome.Redemption is { } used)
            details.Add($"Reducerea de {used.DiscountValue:N2} lei se trece și pe casa de marcat.");

        if (outcome.PointsEarned == 0)
            details.Add("Bonul este prea mic ca să aducă puncte.");

        if (outcome.PromotedToTier is not null)
            details.Add($"A trecut la nivelul {outcome.PromotedToTier.Name}.");

        Finish(outcome.Summary, string.Join(" ", details));
    }

    /// <summary>Clientul își ia doar produsul gratuit, fără să cumpere nimic.</summary>
    private void GiveProductOnly(Reward reward)
    {
        var result = _loyalty.RedeemReward(new RedeemRequest
        {
            CustomerId = Summary!.Customer.Id,
            RewardId = reward.Id,
        }, _services.RequireUser);

        if (result.Failed)
        {
            SetStatus(StatusKind.Error, result.Error!);
            ReloadCustomer();
            return;
        }

        Finish(result.Value!.Summary, $"Predă clientului: {reward.Name}.");
    }

    /// <summary>Gata cu clientul acesta: mesajul rămâne, ecranul așteaptă următorul.</summary>
    private void Finish(CustomerSummary summary, string details)
    {
        var title = $"Gata. {ShortName} are acum {PointsText.Of(summary.PointsBalance)}.";

        ResetToIdentify();
        SetStatus(StatusKind.Success, title, details);
    }

    private void GrantBirthdayBonus()
    {
        if (Summary is null)
            return;

        var result = _loyalty.GrantBirthdayBonus(Summary.Customer.Id, _services.RequireUser);

        if (result.Failed)
        {
            SetStatus(StatusKind.Warning, result.Error!);
            return;
        }

        SetStatus(StatusKind.Success, $"{ShortName} a primit {PointsText.Of(result.Value)} de ziua de naștere.");
        ReloadCustomer();
    }

    // ---------------------------------------------------------- Reîmprospătare

    /// <summary>Reia recompensele, păstrând alegerea clientului dacă mai este posibilă.</summary>
    private void RefreshOffer()
    {
        var selectedId = SelectedReward?.Id;

        _offer = Summary is { Customer.IsActive: true }
            ? _loyalty.GetRewardOffer(Summary.Customer.Id)
            : new RewardOffer();

        RewardChoices.Clear();

        if (_offer.Available.Count > 0)
        {
            RewardChoices.Add(new RewardChoice(null));

            foreach (var reward in _offer.Available)
                RewardChoices.Add(new RewardChoice(reward));

            foreach (var choice in RewardChoices)
                choice.Selected += OnRewardSelected;

            if (RewardChoices.FirstOrDefault(c => c.Reward is not null && c.Reward.Id == selectedId) is { } kept)
                kept.IsSelected = true;
        }

        OnPropertyChanged(nameof(HasRewards), nameof(NextRewardLabel));
    }

    private void OnRewardSelected(object? sender, EventArgs e)
    {
        foreach (var choice in RewardChoices)
        {
            if (!ReferenceEquals(choice, sender))
                choice.IsSelected = false;
        }

        RefreshPreview();
    }

    private void RefreshPreview()
    {
        _campaign = Summary is not null && Gross > 0 ? _loyalty.GetActiveCampaign(Net) : null;
        OnPropertyChanged(nameof(NetPreview), nameof(RewardReminder), nameof(PointsPreview), nameof(RecordLabel));
    }

    /// <summary>Verifică dacă programul are încă un singur cont, cel de administrator.</summary>
    private void RefreshAccountHint()
    {
        try
        {
            _onlyAdminAccount = _services.RequireUser.Role == UserRole.Admin &&
                                _services.Auth.GetUsers().Count <= 1;
        }
        catch (Exception)
        {
            // Un avertisment care nu se poate calcula nu trebuie să oprească ecranul de casă.
            _onlyAdminAccount = false;
        }
    }

    /// <summary>Reîncarcă regulile, după ce administratorul le-a schimbat.</summary>
    public void ReloadRules()
    {
        Rules = _loyalty.GetRules();
        RefreshAccountHint();
        OnPropertyChanged(nameof(Rules), nameof(ShowSingleAccountHint), nameof(AskReceiptNumber),
            nameof(WelcomeLabel), nameof(BirthdayLabel), nameof(BirthdayBonusAvailable));
    }

    private void SetStatus(StatusKind kind, string title, string detail = "")
    {
        StatusKind = kind;
        StatusTitle = title;
        StatusDetail = detail;
    }

    private void ClearStatus() => SetStatus(StatusKind.None, string.Empty);

    /// <summary>Telefonul, grupat ca pe hârtie: 0722 123 456.</summary>
    private static string FormatPhone(string phone) =>
        phone.Length == 10
            ? $"{phone[..4]} {phone[4..7]} {phone[7..]}"
            : phone;
}
