using System.Text.Json;

namespace mk.rdp.doorbell.core
{
    // earlier builds' fields, read from the raw json
    public static class OldSettings
    {
        public static void MoveAcross(string json, DoorbellSettings settings)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            // trusted addresses for everyone, before they moved onto each person
            var everyone = OldTrusted(root);
            if (everyone.Count > 0)
            {
                foreach (var person in settings.People)
                {
                    person.TrustedAddresses.AddRange(everyone.Except(person.TrustedAddresses));
                    person.Bypass = BypassMode.Always;
                }
            }

            // one Home Assistant phone per person, before several were allowed
            if (root.TryGetProperty("People", out var people) && people.ValueKind == JsonValueKind.Array)
            {
                foreach (var old in people.EnumerateArray())
                {
                    var phone = Text(old, "HomeAssistantPhone");
                    var id = Text(old, "Id");
                    var person = settings.People.FirstOrDefault(x => x.Id == id);
                    if (phone != "" && person != null && !person.HomeAssistantPhones.Contains(phone))
                        person.HomeAssistantPhones.Add(phone);
                }
            }

            // one way to ask for everyone, before people
            if (settings.People.Count > 0 || !root.TryGetProperty("Approver", out var approver))
                return;

            var you = new Person { Name = "You", AsksAboutOthers = true };
            switch (approver.GetString())
            {
                case "HomeAssistant":
                    var phone = Text(root, "HomeAssistant", "NotifyService");
                    if (phone != "")
                        you.HomeAssistantPhones.Add(phone);
                    break;
                case "Telegram":
                    if (root.TryGetProperty("Telegram", out var telegram) && telegram.TryGetProperty("ChatId", out var chat))
                        you.TelegramChatId = chat.GetInt64();
                    break;
                case "Ntfy":
                    you.NtfyTopic = Text(root, "Ntfy", "Topic");
                    break;
            }

            settings.People.Add(you);
        }

        // plain lines like "86.12.4.9 # Office", or {"Address": ...} from a test build
        private static List<string> OldTrusted(JsonElement root)
        {
            var found = new List<string>();
            foreach (var name in new[] { "TrustedAddresses", "Trusted" })
            {
                if (!root.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var item in list.EnumerateArray())
                {
                    var line = item.ValueKind == JsonValueKind.String ? item.GetString() ?? "" : Text(item, "Address");
                    var hash = line.IndexOf('#');
                    var address = (hash < 0 ? line : line[..hash]).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (address != null && !found.Contains(address))
                        found.Add(address);
                }
            }

            return found;
        }

        private static string Text(JsonElement element, params string[] path)
        {
            foreach (var name in path)
            {
                if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
                    return "";
            }

            return element.ValueKind == JsonValueKind.String ? element.GetString() ?? "" : "";
        }
    }
}
