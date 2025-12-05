using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Machly.Web.Services
{
    public class RoleIntToStringConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // Si viene como número (int), convertirlo a string del enum
            if (reader.TokenType == JsonTokenType.Number)
            {
                var intValue = reader.GetInt32();
                return intValue switch
                {
                    0 => "Admin",
                    1 => "Provider",
                    2 => "Renter",
                    _ => intValue.ToString()
                };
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
            else
            {
                // Intentar convertir desde el nombre del enum
                var roleInt = value switch
                {
                    "Admin" or "0" => 0,
                    "Provider" or "1" => 1,
                    "Renter" or "2" => 2,
                    _ => 2 // Default a Renter
                };
                writer.WriteNumberValue(roleInt);
            }
        }
    }
}

