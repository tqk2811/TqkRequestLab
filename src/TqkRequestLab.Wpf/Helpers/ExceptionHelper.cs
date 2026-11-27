namespace TqkRequestLab.Wpf.Helpers;

/// <summary>Phân loại exception: lỗi nghiêm trọng thì không được nuốt.</summary>
public static class ExceptionHelper
{
    public static bool IsFatal(Exception ex)
        => ex is OutOfMemoryException or StackOverflowException or AccessViolationException
            or AppDomainUnloadedException or BadImageFormatException or InvalidProgramException
            or System.Threading.ThreadAbortException;
}
