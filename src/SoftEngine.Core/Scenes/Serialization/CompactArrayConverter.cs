using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoftEngine.Core.Scenes.Serialization;

/// <summary>Writes a long list of numbers on one line, where indenting would give each its own.</summary>
public sealed class CompactArrayConverter<T> : JsonConverter<T[]>
    where T : struct, IFormattable
{
    public override T[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<List<T>>(ref reader, options)?.ToArray();

    public override void Write(Utf8JsonWriter writer, T[] value, JsonSerializerOptions options) =>
        writer.WriteRawValue($"[{string.Join(',', value.Select(item => item.ToString(null, CultureInfo.InvariantCulture)))}]");
}
