using Gebeta.Application;
using Gebeta.Documents.Application;
using Gebeta.Documents.Contracts;
using Gebeta.Documents.Domain;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;

namespace Gebeta.Documents.Presentation;

public static class DocumentsEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var r = endpoints.MapGroup("/api/letters").WithTags("Documents: Letters");

        r.MapGet("/incoming", async (Guid companyId, string? show, string? search, DateOnly? from, DateOnly? to, int? page, IQueryHandler<ListLettersQuery, IncomingLetterPageDto> h, CancellationToken ct) =>
                (await h.Handle(new ListLettersQuery(companyId, new LetterFilter(show, search, from, to, page ?? 1)), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListIncomingLetters").RequirePermission(DocumentsPermissions.IncomingRead);
        r.MapPost("/incoming", async (RegisterLetterCommand command, ICommandHandler<RegisterLetterCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RegisterIncomingLetter").RequirePermission(DocumentsPermissions.IncomingCreate);
        r.MapGet("/mine", async (Guid companyId, bool? all, int? page, IQueryHandler<MyLettersQuery, IncomingLetterPageDto> h, CancellationToken ct) =>
                (await h.Handle(new MyLettersQuery(companyId, all ?? false, page ?? 1), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMyLetters").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapGet("/find", async (Guid companyId, string? text, IQueryHandler<FindLettersQuery, IReadOnlyList<FoundLetterDto>> h, CancellationToken ct) =>
                (await h.Handle(new FindLettersQuery(companyId, text), ct).ConfigureAwait(false)).ToHttp())
            .WithName("FindLetters").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapGet("/overdue", async (Guid companyId, IQueryHandler<OverdueLettersQuery, IReadOnlyList<OverdueLetterDto>> h, CancellationToken ct) =>
                (await h.Handle(new OverdueLettersQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListOverdueLetters").RequirePermission(DocumentsPermissions.IncomingRead);
        r.MapGet("/register", async (Guid companyId, RegisterKind kind, DateOnly from, DateOnly to, IQueryHandler<PrintRegisterQuery, IReadOnlyList<RegisterRowDto>> h, CancellationToken ct) =>
                (await h.Handle(new PrintRegisterQuery(companyId, kind, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PrintLetterRegister").RequirePermission(DocumentsPermissions.LettersWork); // which register needs which permission is checked with it
        r.MapPost("/incoming/{id:guid}/remind", async (Guid id, ICommandHandler<LetterStepCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new LetterStepCommand(id, LetterStep.Remind, null), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RemindOfLetter").RequirePermission(DocumentsPermissions.IncomingEdit);
        r.MapGet("/recipients", async (Guid companyId, IQueryHandler<RecipientChoicesQuery, RecipientChoicesDto> h, CancellationToken ct) =>
                (await h.Handle(new RecipientChoicesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListLetterRecipients").RequirePermission(DocumentsPermissions.LettersWork);

        // Whoever may work on letters may ask; which letters they get is decided letter by letter (LetterAccess).
        r.MapGet("/incoming/{id:guid}", async (Guid id, IQueryHandler<GetLetterQuery, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new GetLetterQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetIncomingLetter").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapPut("/incoming/{id:guid}", async (Guid id, LetterDetails body, ICommandHandler<CorrectLetterCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new CorrectLetterCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CorrectIncomingLetter").RequirePermission(DocumentsPermissions.IncomingEdit);
        r.MapPost("/incoming/{id:guid}/dispatch", async (Guid id, DispatchBody body, ICommandHandler<DispatchLetterCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new DispatchLetterCommand(id, body.To, body.Copies, body.ReplyBy, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DispatchIncomingLetter").RequirePermission(DocumentsPermissions.IncomingEdit);
        r.MapPost("/incoming/{id:guid}/forward", async (Guid id, ForwardBody body, ICommandHandler<ForwardLetterCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new ForwardLetterCommand(id, body.To, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ForwardIncomingLetter").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapPost("/incoming/{id:guid}/accept", async (Guid id, StepBody body, ICommandHandler<LetterStepCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new LetterStepCommand(id, LetterStep.Accept, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AcceptIncomingLetter").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapPost("/incoming/{id:guid}/return", async (Guid id, StepBody body, ICommandHandler<LetterStepCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new LetterStepCommand(id, LetterStep.Return, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReturnIncomingLetter").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapPost("/incoming/{id:guid}/close", async (Guid id, StepBody body, ICommandHandler<LetterStepCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new LetterStepCommand(id, LetterStep.Close, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CloseIncomingLetter").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapPost("/incoming/{id:guid}/reopen", async (Guid id, StepBody body, ICommandHandler<LetterStepCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new LetterStepCommand(id, LetterStep.Reopen, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReopenIncomingLetter").RequirePermission(DocumentsPermissions.IncomingEdit);
        r.MapPost("/incoming/{id:guid}/cancel", async (Guid id, StepBody body, ICommandHandler<LetterStepCommand, IncomingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new LetterStepCommand(id, LetterStep.Cancel, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelIncomingLetter").RequirePermission(DocumentsPermissions.IncomingCancel);
        r.MapGet("/incoming/{id:guid}/answers", async (Guid id, IQueryHandler<AnswersQuery, IReadOnlyList<OutgoingLetterRowDto>> h, CancellationToken ct) =>
                (await h.Handle(new AnswersQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAnswersToLetter").RequirePermission(DocumentsPermissions.LettersWork);

        MapOutgoing(r.MapGroup("/outgoing"));
        MapSeals(r);

        // For whoever holds a letter, without an account: its code is all this accepts, and it changes nothing.
        endpoints.MapGet("/api/public/letters/{code}", async (string code, HttpResponse response, IQueryHandler<CheckLetterQuery, LetterCheckDto> h, CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store"; // a letter can be cancelled any time
                return (await h.Handle(new CheckLetterQuery(code), ct).ConfigureAwait(false)).ToHttp();
            })
            .WithTags("Documents: Letters").WithName("CheckLetter").ForPublicPage(); // with several institutions, its address names the institution
    }

    private static void MapSeals(RouteGroupBuilder r)
    {
        // One's own signature: no id anywhere, so nobody can ask for another's.
        r.MapGet("/signature", async (IQueryHandler<GetSignatureQuery, SignatureDto> h, CancellationToken ct) => (await h.Handle(new GetSignatureQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetMySignature").RequirePermission(DocumentsPermissions.OutgoingSign);
        r.MapGet("/signature/picture", async (HttpResponse response, IQueryHandler<SignaturePictureQuery, LetterFile> h, CancellationToken ct) =>
                Picture(response, await h.Handle(new SignaturePictureQuery(), ct).ConfigureAwait(false)))
            .WithName("GetMySignaturePicture").RequirePermission(DocumentsPermissions.OutgoingSign);
        r.MapPost("/signature", async (HttpRequest request, ICommandHandler<SetSignatureCommand, SignatureDto> h, CancellationToken ct) =>
            {
                var (_, picture, refused) = await UploadAsync(request, ct).ConfigureAwait(false);
                return refused ?? (await h.Handle(new SetSignatureCommand(picture), ct).ConfigureAwait(false)).ToHttp();
            })
            .DisableAntiforgery().WithMetadata(Limit).WithName("SetMySignature").RequirePermission(DocumentsPermissions.OutgoingSign);
        r.MapDelete("/signature", async (ICommandHandler<RemoveSignatureCommand, SignatureDto> h, CancellationToken ct) =>
                (await h.Handle(new RemoveSignatureCommand(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RemoveMySignature").RequirePermission(DocumentsPermissions.OutgoingSign);

        // For the QR code of a letter printed from the browser; the final PDF has its own.
        r.MapGet("/check-address", (IConfiguration configuration, IInstitutions institutions, ICurrentInstitution institution) =>
                Results.Ok(new CheckAddressDto(configuration["Documents:PublicUrl"] is { Length: > 0 } site ? site.TrimEnd('/') : null,
                    PublicPages.InstitutionPart(institutions, institution))))
            .WithName("GetLetterCheckAddress").RequirePermission(DocumentsPermissions.LettersWork);

        r.MapGet("/stamps", async (Guid companyId, IQueryHandler<ListStampsQuery, IReadOnlyList<StampDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListStampsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListStamps").RequirePermission(DocumentsPermissions.OutgoingEdit);
        r.MapGet("/stamps/{id:guid}/picture", async (Guid id, HttpResponse response, IQueryHandler<StampPictureQuery, LetterFile> h, CancellationToken ct) =>
                Picture(response, await h.Handle(new StampPictureQuery(id), ct).ConfigureAwait(false)))
            .WithName("GetStampPicture").RequirePermission(DocumentsPermissions.StampsEdit);
        r.MapPost("/stamps", async (HttpRequest request, ICommandHandler<AddStampCommand, StampDto> h, CancellationToken ct) =>
            {
                var (form, picture, refused) = await UploadAsync(request, ct).ConfigureAwait(false);
                return refused ?? (Guid.TryParse(form!["companyId"], out var companyId)
                    ? (await h.Handle(new AddStampCommand(companyId, form["name"].ToString(), picture), ct).ConfigureAwait(false)).ToHttp()
                    : Results.Problem(title: "Say which company the stamp belongs to.", statusCode: StatusCodes.Status400BadRequest));
            })
            .DisableAntiforgery().WithMetadata(Limit).WithName("AddStamp").RequirePermission(DocumentsPermissions.StampsCreate);
        r.MapPut("/stamps/{id:guid}", async (Guid id, StampBody body, ICommandHandler<UpdateStampCommand, StampDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateStampCommand(id, body.Name, body.IsActive), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateStamp").RequirePermission(DocumentsPermissions.StampsEdit);
    }

    private static readonly Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute Limit = new(SealImage.MaxBytes + (64 * 1024));

    private static async Task<(IFormCollection? Form, byte[] Picture, IResult? Refused)> UploadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType || await request.ReadFormAsync(cancellationToken).ConfigureAwait(false) is not { } form || form.Files.GetFile("file") is not { } file)
        {
            return (null, [], Results.Problem(title: "Send the picture as a form upload (multipart/form-data).", statusCode: StatusCodes.Status400BadRequest));
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return (form, buffer.ToArray(), null);
    }

    private static IResult Picture(HttpResponse response, Gebeta.SharedKernel.Result<LetterFile> picture)
    {
        response.Headers.CacheControl = "no-store";
        return picture.IsFailure ? picture.ToHttp() : Results.File(picture.Value.Content, picture.Value.Content[0] == 0x89 ? "image/png" : "image/jpeg");
    }

    /// <summary>The address of this Gebeta as the world reaches it: Documents:PublicUrl, or else the one the user's browser has open.</summary>
    private static string Site(HttpRequest request, IConfiguration configuration) =>
        configuration["Documents:PublicUrl"] is { Length: > 0 } configured ? configured
            : request.Headers.Origin.ToString() is { Length: > 0 } origin && Uri.TryCreate(origin, UriKind.Absolute, out var page) && page.Scheme is "http" or "https" ? origin
            : $"{request.Scheme}://{request.Host}";

    private static void MapOutgoing(RouteGroupBuilder r)
    {
        r.MapGet("/", async (Guid companyId, OutgoingKind? kind, string? show, string? search, DateOnly? from, DateOnly? to, int? page,
                    IQueryHandler<ListOutgoingQuery, OutgoingLetterPageDto> h, CancellationToken ct) =>
                (await h.Handle(new ListOutgoingQuery(companyId, kind, new LetterFilter(show, search, from, to, page ?? 1)), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListOutgoingLetters").RequirePermission(DocumentsPermissions.OutgoingRead);
        r.MapGet("/mine", async (Guid companyId, MyOutgoingBox? box, int? page, IQueryHandler<MyOutgoingQuery, OutgoingLetterPageDto> h, CancellationToken ct) =>
                (await h.Handle(new MyOutgoingQuery(companyId, box ?? MyOutgoingBox.Waiting, page ?? 1), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListMyOutgoingLetters").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapPost("/", async (WriteOutgoingCommand command, ICommandHandler<WriteOutgoingCommand, OutgoingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("WriteOutgoingLetter").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetOutgoingQuery, OutgoingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new GetOutgoingQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetOutgoingLetter").RequirePermission(DocumentsPermissions.LettersWork);
        r.MapPut("/{id:guid}", async (Guid id, OutgoingInput body, ICommandHandler<CorrectOutgoingCommand, OutgoingLetterDto> h, CancellationToken ct) =>
                (await h.Handle(new CorrectOutgoingCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CorrectOutgoingLetter").RequirePermission(DocumentsPermissions.LettersWork);

        r.MapGet("/{id:guid}/pdf", async (Guid id, IQueryHandler<OutgoingPdfQuery, LetterFile> h, CancellationToken ct) =>
                await h.Handle(new OutgoingPdfQuery(id), ct).ConfigureAwait(false) is { IsSuccess: true, Value: var file } ? Results.File(file.Content, "application/pdf", file.Name) : Results.NotFound())
            .WithName("GetOutgoingLetterPdf").RequirePermission(DocumentsPermissions.LettersWork);

        // Writer, reviewers and signer act on their own letters; the last three steps are the office's. Cancelling is either's: the letter decides.
        foreach (var (path, step, permission) in new[]
        {
            ("submit", OutgoingStep.Submit, DocumentsPermissions.LettersWork), ("take-back", OutgoingStep.TakeBack, DocumentsPermissions.LettersWork),
            ("approve", OutgoingStep.Approve, DocumentsPermissions.LettersWork), ("send-back", OutgoingStep.SendBack, DocumentsPermissions.LettersWork),
            ("cancel", OutgoingStep.Cancel, DocumentsPermissions.LettersWork), ("sign", OutgoingStep.Sign, DocumentsPermissions.OutgoingSign), ("finalise", OutgoingStep.Finalise, DocumentsPermissions.OutgoingEdit), ("number", OutgoingStep.Number, DocumentsPermissions.OutgoingEdit),
            ("dispatch", OutgoingStep.Dispatch, DocumentsPermissions.OutgoingEdit), ("deliver", OutgoingStep.Deliver, DocumentsPermissions.OutgoingEdit),
        })
        {
            r.MapPost($"/{{id:guid}}/{path}", async (Guid id, OutgoingStepBody body, HttpRequest request, IConfiguration configuration, IInstitutions institutions, ICurrentInstitution institution,
                    ICommandHandler<OutgoingStepCommand, OutgoingLetterDto> h, CancellationToken ct) =>
                    (await h.Handle(new OutgoingStepCommand(id, step, body.Note, body.Channel, body.On, body.StampId, body.OnPaper, Site(request, configuration), PublicPages.InstitutionPart(institutions, institution)), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{step}OutgoingLetter").RequirePermission(permission);
        }
    }
}

public sealed record DispatchBody(RecipientInput To, IReadOnlyList<RecipientInput>? Copies, DateOnly? ReplyBy, string? Note);

public sealed record ForwardBody(RecipientInput To, string? Note);

public sealed record StepBody(string? Note);

/// <param name="Note">A note or reason; for a delivery, who received the letter.</param>
/// <param name="Channel">For dispatching a letter.</param>
/// <param name="On">For a delivery: the day, today when left out.</param>
public sealed record OutgoingStepBody(string? Note, LetterChannel? Channel, DateOnly? On, Guid? StampId, bool OnPaper);

public sealed record StampBody(string Name, bool IsActive);
