using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace EntityDbClient.Services;

public static class DesignImport
{
    // Older EJServer versions dereference missing modules when importing saved table positions.
    public static byte[] Prepare(byte[] source)
    {
        var text = Encoding.UTF8.GetString(source);
        const string opening = "/*<design>";
        const string closing = "<design>*/";
        int start = text.IndexOf(opening, StringComparison.Ordinal);
        int end = start < 0 ? -1 : text.IndexOf(closing, start + opening.Length, StringComparison.Ordinal);
        if (end < 0) throw new InvalidDataException("此 C# 文件缺少完整的设计模型数据，请选择生成数据库模型代码得到的文件。");
        int payloadStart = start + opening.Length;
        using var compressed = new MemoryStream(Convert.FromBase64String(text[payloadStart..end]));
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        var design = JsonNode.Parse(gzip) as JsonObject ?? throw new InvalidDataException("设计模型数据无效。");
        if (design["TableInModules"] is not JsonArray positions) return source;
        var moduleIds = (design["Modules"] as JsonArray ?? []).Select(x => x?["id"]?.GetValue<int>()).ToHashSet();
        var missing = positions.Where(x => x?["ModuleID"] == null || !moduleIds.Contains(x["ModuleID"]!.GetValue<int>())).ToArray();
        if (missing.Length == 0) return source;
        foreach (var position in missing) positions.Remove(position);
        using var output = new MemoryStream();
        using (var writer = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            writer.Write(Encoding.UTF8.GetBytes(design.ToJsonString()));
        var payload = Convert.ToBase64String(output.ToArray());
        var lines = Enumerable.Range(0, (payload.Length + 199) / 200)
            .Select(i => payload.Substring(i * 200, Math.Min(200, payload.Length - i * 200)));
        return Encoding.UTF8.GetBytes(text[..payloadStart] + "\r\n" + string.Join("\r\n", lines) + "\r\n" + text[end..]);
    }
}
