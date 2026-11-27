using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace mk.rdp.doorbell.core
{
    // encrypted for this pc; a copied file can't be read
    public class SecretConverter : JsonConverter<string>
    {
        private const string Prefix = "dpapi:";
        private static readonly byte[] Entropy = "RDP Doorbell"u8.ToArray();

        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var text = reader.GetString() ?? "";
            if (!text.StartsWith(Prefix) || !OperatingSystem.IsWindows())
                return text;

            try
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(text[Prefix.Length..]), Entropy, DataProtectionScope.LocalMachine);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (CryptographicException)
            {
                // from another PC; it has to be entered again
                return "";
            }
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            if (value == "" || !OperatingSystem.IsWindows())
            {
                writer.WriteStringValue(value);
                return;
            }

            var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.LocalMachine);
            writer.WriteStringValue(Prefix + Convert.ToBase64String(bytes));
        }
    }
}
