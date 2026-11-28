namespace TqkRequestLab.Importers;

/// <summary>Không importer nào nhận ra nội dung đem nhập.</summary>
public class UnknownImportFormatException : ImportException
{
    public UnknownImportFormatException() : base("Unknown import format.") { }
}
