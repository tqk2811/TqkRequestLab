namespace TqkRequestLab.Importers;

/// <summary>Nội dung đem nhập không đúng định dạng.</summary>
public class ImportException : Exception
{
    public ImportException(string message) : base(message) { }

    public ImportException(string message, Exception inner) : base(message, inner) { }
}
