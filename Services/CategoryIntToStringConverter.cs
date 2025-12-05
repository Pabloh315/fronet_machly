using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Machly.Web.Services
{
    public class CategoryIntToStringConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // Si viene como número (int), convertirlo a string del enum
            if (reader.TokenType == JsonTokenType.Number)
            {
                var intValue = reader.GetInt32();
                var categoryEnum = (Machly.Web.Enums.MachineCategory)intValue;
                return categoryEnum.ToString(); // "Servicios", "Semillas", "Caña"
            }
            
            // Si ya viene como string, devolverlo tal cual
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString() ?? string.Empty;
            }
            
            return string.Empty;
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            // Al escribir, convertir string a int
            if (int.TryParse(value, out var intValue))
            {
                writer.WriteNumberValue(intValue);
            }
            else if (Enum.TryParse<Machly.Web.Enums.MachineCategory>(value, true, out var categoryEnum))
            {
                writer.WriteNumberValue((int)categoryEnum);
            }
            else
            {
                writer.WriteStringValue(value);
            }
        }
    }
}

