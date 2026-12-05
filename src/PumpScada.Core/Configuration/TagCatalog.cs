using System.Text.Json;
using PumpScada.Core.Models;

namespace PumpScada.Core.Configuration;

/// <summary>
/// 点位表。tags.json 是上位机和 PLC 之间的"翻译字典"，
/// 修改点位只需要改配置，不需要重新编译。
/// </summary>
public sealed class TagCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    private readonly Dictionary<string, TagDefinition> _byId;

    public TagCatalog(IEnumerable<TagDefinition> tags, ushort blockStart, ushort blockCount)
    {
        Tags = tags.ToList();
        BlockStart = blockStart;
        BlockCount = blockCount;
        _byId = Tags.ToDictionary(t => t.Id, t => t);
    }

    public IReadOnlyList<TagDefinition> Tags { get; }

    public ushort BlockStart { get; }

    public ushort BlockCount { get; }

    public TagDefinition this[string id] => _byId.TryGetValue(id, out var tag)
        ? tag
        : throw new KeyNotFoundException($"tags.json 中没有找到点位：{id}");

    public TagDefinition? Find(string id) => _byId.TryGetValue(id, out var tag) ? tag : null;

    public bool TryGet(string id, out TagDefinition tag) => _byId.TryGetValue(id, out tag!);

    public static TagCatalog Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"点位表不存在：{path}");

        var json = File.ReadAllText(path);
        var file = JsonSerializer.Deserialize<CatalogFile>(json, JsonOptions)
                   ?? throw new InvalidDataException("点位表解析失败。");

        var tags = file.Tags ?? new List<TagDefinition>();
        if (tags.Count == 0)
            throw new InvalidDataException("点位表为空。");

        var duplicated = tags.GroupBy(t => t.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicated is not null)
            throw new InvalidDataException($"点位 Id 重复：{duplicated.Key}");

        return new TagCatalog(tags, file.BlockStart, file.BlockCount);
    }

    public void Save(string path)
    {
        var file = new CatalogFile
        {
            BlockStart = BlockStart,
            BlockCount = BlockCount,
            Tags = Tags.ToList()
        };
        File.WriteAllText(path, JsonSerializer.Serialize(file, JsonOptions));
    }

    private sealed class CatalogFile
    {
        public ushort BlockStart { get; set; }
        public ushort BlockCount { get; set; } = 30;
        public List<TagDefinition>? Tags { get; set; }
    }
}
