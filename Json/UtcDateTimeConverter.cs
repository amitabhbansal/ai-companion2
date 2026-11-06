using System.Text.Json;
using System.Text.Json.Serialization;

public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        return AsUtc(reader.GetDateTime());
    }

    public override void Write(
        Utf8JsonWriter writer,
        DateTime value,
        JsonSerializerOptions options)
    {
        writer.WriteStringValue(AsUtc(value));
    }

    private static DateTime AsUtc(DateTime value)
    {
        // SQL Server drops the DateTime kind. Our stored values are already UTC,
        // so restore the marker without shifting their clock time.
        return value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
    }
}
