using System.Buffers.Binary;
using Gebeta.SharedKernel;

namespace Gebeta.Documents.Domain;

/// <summary>A picture that goes on a letter: a signature or a stamp. PNG or JPEG, small, and of a sane size in pixels.</summary>
public static class SealImage
{
    public const int MaxBytes = 1024 * 1024;
    private const int MaxPixels = 4000;

    public static Result Check(byte[] image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Length is 0 or > MaxBytes)
        {
            return Result.Failure(Error.Validation("The picture is at most 1 MB."));
        }

        return SizeOf(image) is not { } size ? Result.Failure(Error.Validation("Use a PNG or JPEG picture."))
            : size.Width is < 20 or > MaxPixels || size.Height is < 20 or > MaxPixels ? Result.Failure(Error.Validation($"The picture is 20 to {MaxPixels} pixels wide and high."))
            : Result.Success();
    }

    /// <summary>Read from the header, before anything unpacks the picture: a small file can unpack to gigabytes.</summary>
    private static (int Width, int Height)? SizeOf(ReadOnlySpan<byte> b)
    {
        if (b.Length > 24 && b.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return (BinaryPrimitives.ReadInt32BigEndian(b[16..]), BinaryPrimitives.ReadInt32BigEndian(b[20..]));
        }

        if (!b.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return null;
        }

        for (var i = 2; i + 9 < b.Length && b[i] == 0xFF;)
        {
            var marker = b[i + 1];
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return (BinaryPrimitives.ReadUInt16BigEndian(b[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(b[(i + 5)..]));
            }

            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(b[(i + 2)..]);
        }

        return null;
    }
}

/// <summary>The picture of a person's signature. Only they may see, replace or use it; the picture itself is in the files database.</summary>
public sealed class Signature : Entity
{
    private Signature()
    {
    }

    public Signature(Guid userId, Guid fileId)
    {
        (UserId, FileId) = (userId, fileId);
    }

    public Guid UserId { get; private set; }
    public Guid FileId { get; private set; }

    public void Replace(Guid fileId) => FileId = fileId;
}

/// <summary>A stamp of the company (ማኅተም). Its picture cannot be changed, so a letter always names the stamp it bears; a new stamp is a new record.</summary>
public sealed class Stamp : Entity, IAudited
{
    private Stamp()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public Guid FileId { get; private set; }
    public bool IsActive { get; private set; }

    public static Result<Stamp> Create(Guid companyId, string name, Guid fileId)
    {
        var stamp = new Stamp { CompanyId = companyId, FileId = fileId };
        var set = stamp.Update(name, isActive: true);
        return set.IsFailure ? set.Error! : stamp;
    }

    public Result Update(string name, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            return Result.Failure(Error.Validation("Give the stamp a name (at most 100 characters)."));
        }

        (Name, IsActive) = (name.Trim(), isActive);
        return Result.Success();
    }
}
