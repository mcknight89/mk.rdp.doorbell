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
