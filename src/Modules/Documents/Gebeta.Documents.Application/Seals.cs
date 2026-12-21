using Gebeta.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Documents.Application;

/// <summary>Everything that goes on the paper, with names already in the letter's language.</summary>
/// <param name="CheckUrl">What the QR code says; null leaves the QR code out.</param>
public sealed record LetterSheet(string Company, string Tin, OutgoingLetter Letter, string To, string From, IReadOnlyList<string> Copies, byte[] Signature, byte[]? Stamp, string? CheckUrl);

public interface ILetterPdf
{
    byte[] Draw(LetterSheet sheet);

    /// <summary>The picture can be put on a letter.</summary>
    bool CanDraw(byte[] picture);
}

public sealed record GetSignatureQuery : IQuery<SignatureDto>;

public sealed record SignaturePictureQuery : IQuery<LetterFile>;

public sealed record SetSignatureCommand(byte[] Picture) : ICommand<SignatureDto>;

public sealed record RemoveSignatureCommand : ICommand<SignatureDto>;

public sealed record ListStampsQuery(Guid CompanyId) : IQuery<IReadOnlyList<StampDto>>;

public sealed record StampPictureQuery(Guid Id) : IQuery<LetterFile>;

public sealed record AddStampCommand(Guid CompanyId, string Name, byte[] Picture) : ICommand<StampDto>;

public sealed record UpdateStampCommand(Guid Id, string Name, bool IsActive) : ICommand<StampDto>;

public interface ISealRepository
{
    Task<Signature?> SignatureOfAsync(Guid userId, CancellationToken cancellationToken);
    Task<Stamp?> StampAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<StampDto>> StampsAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(Signature signature);
    void Remove(Signature signature);
    void Add(Stamp stamp);
}

/// <summary>A person's own signature: nobody else, administrators included, can see or use it through Gebeta.</summary>
public sealed class SignatureHandler(ISealRepository seals, IOutgoingRepository letters, ICompanyUsers people, IFileVault vault, ILetterPdf pdf, IDocumentsUnitOfWork unitOfWork, ICurrentUser currentUser,
    TimeProvider clock)
    : IQueryHandler<GetSignatureQuery, SignatureDto>, IQueryHandler<SignaturePictureQuery, LetterFile>, ICommandHandler<SetSignatureCommand, SignatureDto>,
      ICommandHandler<RemoveSignatureCommand, SignatureDto>
{
    /// <summary>The web app answers this code by asking for the password and coming back.</summary>
    public static readonly Error SignInAgain = new("sign_in_again", "Type your password again, so that Gebeta knows it is you.");

    private static readonly TimeSpan JustNow = TimeSpan.FromMinutes(5);

    public static bool SignedInJustNow(ICurrentUser user, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.SignedInAt is { } at && now - at <= JustNow && at - now <= TimeSpan.FromMinutes(1); // the sign-in server's clock may be a little ahead
    }

    public async Task<Result<SignatureDto>> Handle(GetSignatureQuery query, CancellationToken cancellationToken) =>
        ToDto(await MineAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<LetterFile>> Handle(SignaturePictureQuery query, CancellationToken cancellationToken) =>
        await MineAsync(cancellationToken).ConfigureAwait(false) is { } mine && await vault.ReadAsync(mine.FileId, cancellationToken).ConfigureAwait(false) is { } picture
            ? new LetterFile("signature", picture) : new Error("not_found", "You have not put your signature in Gebeta.");

    public async Task<Result<SignatureDto>> Handle(SetSignatureCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = clock.GetUtcNow();
        if (await people.CurrentAsync(cancellationToken).ConfigureAwait(false) is not { } me)
        {
            return Error.Validation("Sign in first.");
        }

        if (!SignedInJustNow(currentUser, now))
        {
            return SignInAgain;
        }

        if (SealImage.Check(command.Picture) is { IsFailure: true } refused)
        {
            return refused.Error!;
        }

        if (!pdf.CanDraw(command.Picture))
        {
            return Error.Validation("This picture cannot be put on a letter. Save it as an ordinary PNG or JPEG.");
        }

        var mine = await seals.SignatureOfAsync(me.Id, cancellationToken).ConfigureAwait(false);
        var old = mine?.FileId;
        var file = await vault.SaveAsync(command.Picture, cancellationToken).ConfigureAwait(false);
        if (mine is null)
        {
            mine = new Signature(me.Id, file);
            seals.Add(mine);
        }

        mine.Replace(file);
        mine.CreatedAt = now;
        mine.CreatedBy = me.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await ForgetAsync(old, cancellationToken).ConfigureAwait(false);
        return ToDto(mine);
    }

    public async Task<Result<SignatureDto>> Handle(RemoveSignatureCommand command, CancellationToken cancellationToken)
    {
        if (await MineAsync(cancellationToken).ConfigureAwait(false) is { } mine)
        {
            seals.Remove(mine);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await ForgetAsync(mine.FileId, cancellationToken).ConfigureAwait(false);
        }

        return ToDto(null);
    }

    /// <summary>Deletes the picture, unless a letter signed with it still waits for its final PDF.</summary>
    private async Task ForgetAsync(Guid? file, CancellationToken cancellationToken)
    {
        if (file is { } id && !await letters.NeedsSignatureAsync(id, cancellationToken).ConfigureAwait(false))
        {
            await vault.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<Signature?> MineAsync(CancellationToken cancellationToken) =>
        await people.CurrentAsync(cancellationToken).ConfigureAwait(false) is { } me ? await seals.SignatureOfAsync(me.Id, cancellationToken).ConfigureAwait(false) : null;

    private static SignatureDto ToDto(Signature? s) => new(s is not null, s?.CreatedAt);
}

/// <summary>The company's stamps. Which letters bear one stands in the letters themselves.</summary>
public sealed class StampHandler(ISealRepository seals, ICompanyAccess companies, IFileVault vault, ILetterPdf pdf, IDocumentsUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
    : IQueryHandler<ListStampsQuery, IReadOnlyList<StampDto>>, IQueryHandler<StampPictureQuery, LetterFile>, ICommandHandler<AddStampCommand, StampDto>, ICommandHandler<UpdateStampCommand, StampDto>
{
    public async Task<Result<IReadOnlyList<StampDto>>> Handle(ListStampsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await companies.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Result.Success(await seals.StampsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)) : Error.NotFound("Company", query.CompanyId);
    }

    public async Task<Result<LetterFile>> Handle(StampPictureQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await MineAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } stamp && await vault.ReadAsync(stamp.FileId, cancellationToken).ConfigureAwait(false) is { } picture
            ? new LetterFile("stamp", picture) : Error.NotFound("Stamp", query.Id);
    }

    public async Task<Result<StampDto>> Handle(AddStampCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await companies.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (!SignatureHandler.SignedInJustNow(currentUser, clock.GetUtcNow()))
        {
            return SignatureHandler.SignInAgain;
        }

        if (SealImage.Check(command.Picture) is { IsFailure: true } refused)
        {
            return refused.Error!;
        }

        if (Stamp.Create(command.CompanyId, command.Name, Guid.Empty) is { IsFailure: true } unnamed)
        {
            return unnamed.Error!;
        }

        if (!pdf.CanDraw(command.Picture))
        {
            return Error.Validation("This picture cannot be put on a letter. Save it as an ordinary PNG or JPEG.");
        }

        var stamp = Stamp.Create(command.CompanyId, command.Name, await vault.SaveAsync(command.Picture, cancellationToken).ConfigureAwait(false)).Value;
        stamp.CreatedAt = clock.GetUtcNow();
        stamp.CreatedBy = currentUser.Username;
        seals.Add(stamp);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new StampDto(stamp.Id, stamp.Name, stamp.IsActive, 0, null);
    }

    public async Task<Result<StampDto>> Handle(UpdateStampCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await MineAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } stamp)
        {
            return Error.NotFound("Stamp", command.Id);
        }

        if (stamp.Update(command.Name, command.IsActive) is { IsFailure: true } refused)
        {
            return refused.Error!;
        }

        stamp.ModifiedAt = clock.GetUtcNow();
        stamp.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await seals.StampsAsync(stamp.CompanyId, cancellationToken).ConfigureAwait(false)).First(s => s.Id == stamp.Id);
    }

    private async Task<Stamp?> MineAsync(Guid id, CancellationToken cancellationToken) =>
        await seals.StampAsync(id, cancellationToken).ConfigureAwait(false) is { } stamp && await companies.CanAccessAsync(stamp.CompanyId, cancellationToken).ConfigureAwait(false) ? stamp : null;
}
