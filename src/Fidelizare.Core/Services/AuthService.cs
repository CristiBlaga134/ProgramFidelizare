using System.Globalization;
using Fidelizare.Core.Abstractions;
using Fidelizare.Core.Model;

namespace Fidelizare.Core.Services;

/// <summary>
/// Autentificarea și gestiunea conturilor de personal.
///
/// Programul ține evidența unor beneficii cu valoare reală, deci trebuie să se
/// știe cine a acordat ce. Conturile separate pe casier nu sunt birocrație:
/// fără ele, registrul de audit nu ar spune nimic util.
/// </summary>
public sealed class AuthService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    private readonly IUnitOfWorkFactory _factory;
    private readonly IClock _clock;

    /// <summary>
    /// Încercările eșuate, ținute în memorie. Nu se salvează în baza de date
    /// intenționat: blocarea trebuie să încetinească o încercare de ghicire în
    /// sesiunea curentă, nu să lase un casier blocat definitiv după o repornire.
    /// </summary>
    private readonly Dictionary<string, (int Count, DateTime LastAttempt)> _failedAttempts = new(StringComparer.OrdinalIgnoreCase);

    public AuthService(IUnitOfWorkFactory factory, IClock clock)
    {
        _factory = factory;
        _clock = clock;
    }

    public OperationResult<AppUser> Login(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username))
            return OperationResult<AppUser>.Fail("Introdu numele de utilizator.");

        username = username.Trim();

        if (IsLockedOut(username, out var remaining))
            return OperationResult<AppUser>.Fail(
                $"Prea multe încercări eșuate. Mai încearcă peste {remaining.Minutes} min {remaining.Seconds} sec.");

        using var uow = _factory.Create();
        var user = uow.Users.GetByUsername(username);

        // Mesaj identic pentru utilizator inexistent și parolă greșită: altfel
        // s-ar putea afla care conturi există.
        if (user is null ||
            !PasswordHasher.Verify(password, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
        {
            RegisterFailure(username);
            return OperationResult<AppUser>.Fail("Nume de utilizator sau parolă incorecte.");
        }

        if (!user.IsActive)
        {
            RegisterFailure(username);
            return OperationResult<AppUser>.Fail("Contul este dezactivat. Contactează administratorul.");
        }

        _failedAttempts.Remove(username);

        user.LastLoginAt = _clock.Now;
        uow.Users.Update(user);
        uow.Commit();

        return OperationResult<AppUser>.Ok(user);
    }

    public OperationResult ChangePassword(int userId, string currentPassword, string newPassword)
    {
        var strength = PasswordHasher.ValidateStrength(newPassword);
        if (strength is not null)
            return OperationResult.Fail(strength);

        using var uow = _factory.Create();

        var user = uow.Users.GetById(userId);
        if (user is null)
            return OperationResult.Fail("Contul nu a fost găsit.");

        if (!PasswordHasher.Verify(currentPassword, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
            return OperationResult.Fail("Parola actuală este incorectă.");

        if (PasswordHasher.Verify(newPassword, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
            return OperationResult.Fail("Noua parolă trebuie să fie diferită de cea actuală.");

        ApplyPassword(user, newPassword);
        user.MustChangePassword = false;
        uow.Users.Update(user);

        uow.Audit.Insert(new AuditEntry
        {
            OccurredAt = _clock.Now,
            UserId = user.Id,
            UserName = user.Username,
            Action = "PasswordChanged",
            EntityType = "User",
            EntityId = user.Id,
            Details = "Parolă schimbată de titularul contului.",
        });

        uow.Commit();
        return OperationResult.Ok();
    }

    public IReadOnlyList<AppUser> GetUsers()
    {
        using var uow = _factory.Create();
        return uow.Users.GetAll();
    }

    public OperationResult<AppUser> CreateUser(AppUser user, string password, AppUser actor)
    {
        if (!actor.CanConfigureProgram)
            return OperationResult<AppUser>.Fail("Doar administratorul poate crea conturi.");

        var error = ValidateUser(user) ?? PasswordHasher.ValidateStrength(password);
        if (error is not null)
            return OperationResult<AppUser>.Fail(error);

        using var uow = _factory.Create();

        user.Username = user.Username.Trim();

        if (uow.Users.UsernameExists(user.Username))
            return OperationResult<AppUser>.Fail($"Utilizatorul „{user.Username}” există deja.");

        ApplyPassword(user, password);
        user.CreatedAt = _clock.Now;
        user.Id = uow.Users.Insert(user);

        uow.Audit.Insert(new AuditEntry
        {
            OccurredAt = _clock.Now,
            UserId = actor.Id,
            UserName = actor.Username,
            Action = "UserCreated",
            EntityType = "User",
            EntityId = user.Id,
            Details = $"{user.Username} ({user.RoleLabel})",
        });

        uow.Commit();
        return OperationResult<AppUser>.Ok(user);
    }

    public OperationResult UpdateUser(AppUser user, AppUser actor)
    {
        if (!actor.CanConfigureProgram)
            return OperationResult.Fail("Doar administratorul poate modifica conturi.");

        var error = ValidateUser(user);
        if (error is not null)
            return OperationResult.Fail(error);

        using var uow = _factory.Create();

        var existing = uow.Users.GetById(user.Id);
        if (existing is null)
            return OperationResult.Fail("Contul nu a fost găsit.");

        user.Username = user.Username.Trim();

        if (uow.Users.UsernameExists(user.Username, user.Id))
            return OperationResult.Fail($"Utilizatorul „{user.Username}” există deja.");

        // Nu se permite rămânerea fără niciun administrator activ: aplicația ar
        // deveni neconfigurabilă și ar trebui intervenit direct în baza de date.
        var losesAdmin = existing is { Role: UserRole.Admin, IsActive: true } &&
                         (user.Role != UserRole.Admin || !user.IsActive);

        if (losesAdmin && uow.Users.CountActiveAdmins(exceptUserId: user.Id) == 0)
            return OperationResult.Fail("Trebuie să rămână cel puțin un administrator activ.");

        // Parola se schimbă doar prin metodele dedicate.
        user.PasswordHash = existing.PasswordHash;
        user.PasswordSalt = existing.PasswordSalt;
        user.PasswordIterations = existing.PasswordIterations;
        user.CreatedAt = existing.CreatedAt;
        user.LastLoginAt = existing.LastLoginAt;

        uow.Users.Update(user);

        // Codul de recuperare ține de rolul de administrator: dacă rolul se ia, un
        // cod rămas pe hârtie nu trebuie să redevină valabil la o repromovare.
        if (losesAdmin)
            ClearRecoveryCode(uow, user.Id);

        uow.Audit.Insert(new AuditEntry
        {
            OccurredAt = _clock.Now,
            UserId = actor.Id,
            UserName = actor.Username,
            Action = "UserUpdated",
            EntityType = "User",
            EntityId = user.Id,
            Details = $"{user.Username}: rol {existing.RoleLabel} → {user.RoleLabel}, " +
                      $"activ {existing.IsActive} → {user.IsActive}",
        });

        uow.Commit();
        return OperationResult.Ok();
    }

    /// <summary>Resetează parola altui utilizator; acesta va fi obligat să o schimbe la următoarea intrare.</summary>
    public OperationResult ResetPassword(int userId, string newPassword, AppUser actor)
    {
        if (!actor.CanConfigureProgram)
            return OperationResult.Fail("Doar administratorul poate reseta parole.");

        var strength = PasswordHasher.ValidateStrength(newPassword);
        if (strength is not null)
            return OperationResult.Fail(strength);

        using var uow = _factory.Create();

        var user = uow.Users.GetById(userId);
        if (user is null)
            return OperationResult.Fail("Contul nu a fost găsit.");

        ApplyPassword(user, newPassword);
        user.MustChangePassword = true;
        uow.Users.Update(user);

        // Parola se resetează și când contul nu mai e sigur, iar atunci nici codul
        // vechi nu mai e. Titularul primește altul la următoarea autentificare.
        ClearRecoveryCode(uow, user.Id);

        uow.Audit.Insert(new AuditEntry
        {
            OccurredAt = _clock.Now,
            UserId = actor.Id,
            UserName = actor.Username,
            Action = "PasswordReset",
            EntityType = "User",
            EntityId = user.Id,
            Details = $"Parolă resetată pentru {user.Username}.",
        });

        uow.Commit();
        _failedAttempts.Remove(user.Username);
        return OperationResult.Ok();
    }

    // ------------------------------------------------------- Recuperarea parolei

    private const string RecoveryKeyPrefix = "auth.recovery.";

    /// <summary>
    /// Încercările de cod se numără separat de cele de parolă: cine ajunge la
    /// recuperare tocmai și-a greșit parola de câteva ori și nu trebuie să o
    /// găsească deja blocată. Numele nu poate fi al unui cont, fiind sub 3 caractere.
    /// </summary>
    private const string RecoveryAttemptsKey = "#";

    /// <summary>
    /// Adevărat dacă utilizatorul este administrator și nu are încă un cod. Parolele
    /// celorlalți le resetează administratorul, deci ei nu au nevoie de cod.
    /// </summary>
    public bool NeedsRecoveryCode(AppUser user) =>
        user.CanConfigureProgram && GetRecoveryCodeDate(user.Id) is null;

    /// <summary>Când a fost făcut codul de recuperare al contului, sau null dacă nu are unul.</summary>
    public DateTime? GetRecoveryCodeDate(int userId)
    {
        using var uow = _factory.Create();
        return ReadRecoveryCode(uow, userId)?.CreatedAt;
    }

    /// <summary>
    /// Pune în folosință un cod de recuperare, după ce titularul a confirmat că l-a
    /// notat. Se păstrează doar amprenta, ca la parole; codul vechi încetează.
    ///
    /// Parola se cere din nou: altfel, cine găsește programul deschis pe contul
    /// administratorului și-ar putea face un cod cu care să intre oricând.
    /// </summary>
    public OperationResult SetRecoveryCode(int userId, string code, string password)
    {
        var normalized = RecoveryCode.Normalize(code);
        if (normalized is null)
            return OperationResult.Fail("Codul de recuperare nu are forma corectă.");

        using var uow = _factory.Create();

        var user = uow.Users.GetById(userId);
        if (user is null)
            return OperationResult.Fail("Contul nu a fost găsit.");

        if (!user.IsActive || !user.CanConfigureProgram)
            return OperationResult.Fail("Doar un administrator activ poate avea cod de recuperare.");

        if (!PasswordHasher.Verify(password, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
            return OperationResult.Fail("Parola este incorectă.");

        var (hash, salt, iterations) = PasswordHasher.Create(normalized);
        uow.Settings.Set(RecoveryKeyPrefix + user.Id, string.Join('|',
            _clock.Now.ToString("O", CultureInfo.InvariantCulture),
            iterations.ToString(CultureInfo.InvariantCulture),
            salt,
            hash));

        uow.Audit.Insert(new AuditEntry
        {
            OccurredAt = _clock.Now,
            UserId = user.Id,
            UserName = user.Username,
            Action = "RecoveryCodeCreated",
            EntityType = "User",
            EntityId = user.Id,
            Details = "Cod de recuperare nou. Cel vechi, dacă exista, nu mai e valabil.",
        });

        uow.Commit();
        return OperationResult.Ok();
    }

    /// <summary>
    /// Pune o parolă nouă administratorului căruia îi aparține codul. Numele nu se
    /// cere: codul e destul de lung ca să spună singur al cui este, iar cine a uitat
    /// parola poate să fi uitat și cum și-a scris numele.
    ///
    /// Codul merge o singură dată. La următoarea autentificare se face altul.
    /// </summary>
    public OperationResult<AppUser> RecoverPassword(string code, string newPassword)
    {
        if (IsLockedOut(RecoveryAttemptsKey, out var remaining))
            return OperationResult<AppUser>.Fail(
                $"Prea multe coduri greșite. Mai încearcă peste {remaining.Minutes} min {remaining.Seconds} sec.");

        var normalized = RecoveryCode.Normalize(code);
        if (normalized is null)
            return OperationResult<AppUser>.Fail(
                $"Codul de recuperare are {RecoveryCode.Length} litere și cifre. Verifică dacă l-ai scris întreg; " +
                "nu conține 0, O, 1 sau I.");

        var strength = PasswordHasher.ValidateStrength(newPassword);
        if (strength is not null)
            return OperationResult<AppUser>.Fail(strength);

        using var uow = _factory.Create();

        var user = uow.Users.GetAll()
            .Where(u => u.IsActive && u.CanConfigureProgram)
            .FirstOrDefault(u => ReadRecoveryCode(uow, u.Id) is { } stored &&
                                 PasswordHasher.Verify(normalized, stored.Hash, stored.Salt, stored.Iterations));

        if (user is null)
        {
            RegisterFailure(RecoveryAttemptsKey);
            return OperationResult<AppUser>.Fail("Codul de recuperare nu este corect sau a fost deja folosit.");
        }

        ApplyPassword(user, newPassword);
        user.MustChangePassword = false;
        uow.Users.Update(user);
        ClearRecoveryCode(uow, user.Id);

        uow.Audit.Insert(new AuditEntry
        {
            OccurredAt = _clock.Now,
            UserId = user.Id,
            UserName = user.Username,
            Action = "PasswordRecovered",
            EntityType = "User",
            EntityId = user.Id,
            Details = "Parolă nouă, pusă cu codul de recuperare.",
        });

        uow.Commit();

        _failedAttempts.Remove(RecoveryAttemptsKey);
        _failedAttempts.Remove(user.Username);
        return OperationResult<AppUser>.Ok(user);
    }

    private static (DateTime CreatedAt, int Iterations, string Salt, string Hash)? ReadRecoveryCode(
        IUnitOfWork uow, int userId)
    {
        var parts = uow.Settings.Get(RecoveryKeyPrefix + userId)?.Split('|');

        if (parts is not { Length: 4 } ||
            !DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var createdAt) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var iterations))
        {
            return null;
        }

        return (createdAt, iterations, parts[2], parts[3]);
    }

    private static void ClearRecoveryCode(IUnitOfWork uow, int userId) =>
        uow.Settings.Set(RecoveryKeyPrefix + userId, string.Empty);

    private static void ApplyPassword(AppUser user, string password)
    {
        var (hash, salt, iterations) = PasswordHasher.Create(password);
        user.PasswordHash = hash;
        user.PasswordSalt = salt;
        user.PasswordIterations = iterations;
    }

    private static string? ValidateUser(AppUser user)
    {
        if (string.IsNullOrWhiteSpace(user.Username))
            return "Numele este obligatoriu.";

        var name = user.Username.Trim();

        if (name.Length < 3)
            return "Numele trebuie să aibă cel puțin 3 caractere.";

        if (name.Length > 60)
            return "Numele este prea lung.";

        // Spațiile sunt permise: numele este acum și cel afișat în rapoarte, deci
        // „Ana Popescu” trebuie să fie o valoare validă, nu doar „ana”.
        return null;
    }

    private bool IsLockedOut(string username, out TimeSpan remaining)
    {
        remaining = TimeSpan.Zero;

        if (!_failedAttempts.TryGetValue(username, out var entry))
            return false;

        if (entry.Count < MaxFailedAttempts)
            return false;

        var elapsed = _clock.Now - entry.LastAttempt;
        if (elapsed >= LockoutDuration)
        {
            _failedAttempts.Remove(username);
            return false;
        }

        remaining = LockoutDuration - elapsed;
        return true;
    }

    private void RegisterFailure(string username)
    {
        var count = _failedAttempts.TryGetValue(username, out var entry) ? entry.Count + 1 : 1;
        _failedAttempts[username] = (count, _clock.Now);
    }
}
