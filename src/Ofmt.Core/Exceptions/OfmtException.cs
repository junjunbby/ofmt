namespace Ofmt.Core.Exceptions;

public class OfmtException : Exception
{
    public OfmtException(string code, string message, string? details = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        Details = details;
    }

    public string Code { get; }

    public string? Details { get; }
}

public sealed class MeshImportException : OfmtException
{
    public MeshImportException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}

public sealed class TextureProcessingException : OfmtException
{
    public TextureProcessingException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}

public sealed class BlenderException : OfmtException
{
    public BlenderException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}

public sealed class PipelineException : OfmtException
{
    public PipelineException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}
