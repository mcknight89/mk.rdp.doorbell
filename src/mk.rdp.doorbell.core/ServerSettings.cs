using System.Text.Json.Serialization;

namespace mk.rdp.doorbell.core
{
    // the shared part of each way to ask; who to reach (phone, chat, topic) lives on each person

    public class HomeAssistantSettings
    {
        public string Url { get; set; } = "";

        [JsonConverter(typeof(SecretConverter))]
        public string Token { get; set; } = "";
    }

    public class TelegramSettings
    {
        [JsonConverter(typeof(SecretConverter))]
        public string BotToken { get; set; } = "";

        public string ApiBase { get; set; } = "https://api.telegram.org";
    }

    public class NtfySettings
    {
        public string Server { get; set; } = "https://ntfy.sh";

        // the Android app subscribes from an ntfy:// link; https links don't open it
        public string SubscribeLink(string topic)
        {
            return $"ntfy://{new Uri(Server).Authority}/{topic}";
        }
    }
}
