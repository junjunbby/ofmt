namespace OnyxStudio.Core.Exceptions;

public class OnyxStudioException : Exception
{
    public OnyxStudioException(string code, string message, string? details = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        Details = details;
    }

    public string Code { get; }

    public string? Details { get; }
}

public sealed class MeshImportException : OnyxStudioException
{
    public MeshImportException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}

public sealed class TextureProcessingException : OnyxStudioException
{
    public TextureProcessingException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}

public sealed class BlenderException : OnyxStudioException
{
    public BlenderException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}

public sealed class PipelineException : OnyxStudioException
{
    public PipelineException(string code, string message, string? details = null, Exception? innerException = null)
        : base(code, message, details, innerException)
    {
    }
}
