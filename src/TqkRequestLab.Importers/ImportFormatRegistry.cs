using TqkRequestLab.Importers.Curl;
using TqkRequestLab.Importers.Interfaces;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Importers.Insomnia;
using TqkRequestLab.Importers.HttpFile;
using TqkRequestLab.Importers.Har;
using TqkRequestLab.Importers.Postman;

namespace TqkRequestLab.Importers;

/// <summary>Danh sách định dạng nhập/xuất có sẵn và đoán định dạng theo nội dung.</summary>
public class ImportFormatRegistry
{
    public ImportFormatRegistry()
    {
        // Thứ tự đoán: định dạng có dấu hiệu chắc chắn trước, cURL/.http (đoán theo chữ) sau cùng.
        Importers =
        [
            new PostmanImporter(),
            new HarImporter(),
            new HttpFileImporter(),
            new InsomniaV4Importer(),
            new InsomniaV5Importer(),
            new CurlImporter(),
        ];
        Exporters =
        [
            new PostmanExporter(),
            new HarExporter(),
            new HttpFileExporter(),
            new InsomniaV4Exporter(),
            new InsomniaV5Exporter(),
            new CurlExporter(),
        ];
    }

    public IReadOnlyList<ICollectionImporter> Importers { get; }

    public IReadOnlyList<ICollectionExporter> Exporters { get; }

    public ICollectionImporter? Detect(string content) => Importers.FirstOrDefault(i => i.CanRead(content));

    /// <exception cref="ImportException">Không nhận ra định dạng hoặc nội dung lỗi.</exception>
    public ImportedCollection Read(string content, string? sourceName = null)
    {
        ICollectionImporter importer = Detect(content) ?? throw new ImportException("Unrecognized import format.");
        return importer.Read(content, sourceName);
    }
}
