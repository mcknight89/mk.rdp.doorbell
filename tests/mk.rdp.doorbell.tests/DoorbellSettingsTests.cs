using mk.rdp.doorbell.core;
using Xunit;

namespace mk.rdp.doorbell.tests
{
    public class DoorbellSettingsTests
    {
        [Fact]
        public void KeepsWhatWasSaved()
        {
            var path = Path.Combine(Path.GetTempPath(), "doorbell-" + Guid.NewGuid().ToString("N"), "settings.json");
            try
            {
                var settings = new DoorbellSettings();
                settings.Gateway.ListenPort = 4000;
                settings.People.Add(new Person { Name = "Mike", Usernames = ["mike"], NtfyTopic = "doorbell-abc", AsksAboutOthers = true, TrustedAddresses = ["192.168.1.0/24"] });
                settings.BlockedFirewallRules = ["Remote Desktop - User Mode (TCP-In)"];
                settings.Save(path);

                var loaded = DoorbellSettings.Load(path);

                Assert.Equal(4000, loaded.Gateway.ListenPort);
                var mike = Assert.Single(loaded.People);
                Assert.Equal(["mike"], mike.Usernames);
                Assert.Equal("doorbell-abc", mike.NtfyTopic);
                Assert.True(mike.AsksAboutOthers);
                Assert.Equal(["192.168.1.0/24"], mike.TrustedAddresses);
                Assert.Equal(["Remote Desktop - User Mode (TCP-In)"], loaded.BlockedFirewallRules);
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        [Fact]
        public void MovesOldSettingsToTheFirstPerson()
        {
            var path = Path.Combine(Path.GetTempPath(), "doorbell-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, """
                    { "Approver": "HomeAssistant", "HomeAssistant": { "Url": "http://ha", "Token": "t", "NotifyService": "mobile_app_pixel" },
                      "Ntfy": { "Server": "https://ntfy.sh", "Topic": "doorbell-old" } }
                    """);

                var loaded = DoorbellSettings.Load(path);

                var you = Assert.Single(loaded.People);
                Assert.Equal(["mobile_app_pixel"], you.HomeAssistantPhones);
                Assert.Equal("", you.NtfyTopic);
                Assert.True(you.AsksAboutOthers);
                Assert.Equal("http://ha", loaded.HomeAssistant.Url);
                Assert.Equal("t", loaded.HomeAssistant.Token);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void MovesOldTrustedAddressesOntoEachPerson()
        {
            var path = Path.Combine(Path.GetTempPath(), "doorbell-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, """
                    { "TrustedAddresses": [ "86.12.4.9", "192.168.1.0/24 # Home" ],
                      "People": [ { "Name": "Mike", "Usernames": ["mike"] }, { "Name": "Steve", "TrustedAddresses": ["86.12.4.9"] } ] }
                    """);

                var loaded = DoorbellSettings.Load(path);

                Assert.Equal(["86.12.4.9", "192.168.1.0/24"], loaded.People[0].TrustedAddresses);
                Assert.Equal(["86.12.4.9", "192.168.1.0/24"], loaded.People[1].TrustedAddresses);
                Assert.All(loaded.People, x => Assert.Equal(BypassMode.Always, x.Bypass));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void MovesASinglePhoneIntoTheList()
        {
            var path = Path.Combine(Path.GetTempPath(), "doorbell-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(path, """{ "People": [ { "Id": "m1", "Name": "Mike", "HomeAssistantPhone": "mobile_app_pixel" } ] }""");

                var mike = Assert.Single(DoorbellSettings.Load(path).People);

                Assert.Equal(["mobile_app_pixel"], mike.HomeAssistantPhones);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void KeepsTokensOutOfTheFileInPlainText()
        {
            var path = Path.Combine(Path.GetTempPath(), "doorbell-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var settings = new DoorbellSettings();
                settings.HomeAssistant.Token = "ha-secret-token";
                settings.Telegram.BotToken = "123:telegram-secret";
                settings.Save(path);

                var text = File.ReadAllText(path);
                Assert.DoesNotContain("ha-secret-token", text);
                Assert.DoesNotContain("telegram-secret", text);

                var loaded = DoorbellSettings.Load(path);
                Assert.Equal("ha-secret-token", loaded.HomeAssistant.Token);
                Assert.Equal("123:telegram-secret", loaded.Telegram.BotToken);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void KeepsOutOnlyWhenAsked()
        {
            var settings = new DoorbellSettings();
            settings.People.Add(new Person { Usernames = ["mike", "admin"] });

            Assert.Empty(settings.KnownUsernames());

            settings.KeepOutUnknownUsernames = true;
            Assert.Equal(["mike", "admin"], settings.KnownUsernames());
        }

        [Fact]
        public void StartsWithDefaultsWhenThereIsNoFile()
        {
            var loaded = DoorbellSettings.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"));

            Assert.Equal(3390, loaded.Gateway.ListenPort);
            Assert.Empty(loaded.People);
        }

        [Fact]
        public void MakesLongRandomTopics()
        {
            var first = DoorbellSettings.NewTopic();

            Assert.StartsWith("doorbell-", first);
            Assert.Equal(33, first.Length);
            Assert.NotEqual(first, DoorbellSettings.NewTopic());
        }

        [Fact]
        public void LinksThePhoneAppToTheTopic()
        {
            var settings = new NtfySettings { Server = "https://ntfy.sh/" };

            Assert.Equal("ntfy://ntfy.sh/doorbell-abc", settings.SubscribeLink("doorbell-abc"));
        }
    }
}
