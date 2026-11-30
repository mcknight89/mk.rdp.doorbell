using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop
{
    // loopback isn't filtered, so the doorbell still reaches rdp after a block
    public class Firewall
    {
        private const int Tcp = 6;
        private const int Udp = 17;
        private const int AnyProtocol = 256;
        private const int Inbound = 1;
        private const int Allow = 1;
        private const int AllProfiles = 0x7FFFFFFF;
        private static string DoorbellRule => AppPaths.Name;

        private readonly dynamic _policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;

        // enabled rules that let people reach the port without the doorbell
        public List<string> OpenRules(int port)
        {
            var names = new List<string>();
            foreach (var rule in Matching(port))
            {
                if ((bool)rule.Enabled)
                    names.Add((string)rule.Name);
            }

            return names.Distinct().ToList();
        }

        public bool IsOpen(int port)
        {
            return Matching(port).Any(x => (bool)x.Enabled);
        }

        public void SetEnabled(int port, IEnumerable<string> names, bool enabled)
        {
            var wanted = names.ToHashSet();
            foreach (var rule in Matching(port))
            {
                if (wanted.Contains((string)rule.Name))
                    rule.Enabled = enabled;
            }
        }

        // tcp for the connection, udp for the smoother traffic remote desktop adds once connected
        public void OpenDoorbellPort(int port)
        {
            AddRule(DoorbellRule, Tcp, port);
            AddRule(DoorbellRule + " (UDP)", Udp, port);
        }

        private void AddRule(string name, int protocol, int port)
        {
            try
            {
                _policy.Rules.Remove(name);
            }
            catch (Exception)
            {
            }

            dynamic rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule")!)!;
            rule.Name = name;
            rule.Description = "Lets connections reach RDP Doorbell, which asks your phone before passing them on";
            rule.Protocol = protocol;
            rule.LocalPorts = port.ToString();
            rule.Direction = Inbound;
            rule.Action = Allow;
            rule.Profiles = AllProfiles;
            rule.Enabled = true;
            _policy.Rules.Add(rule);
        }

        private List<dynamic> Matching(int port)
        {
            var rules = new List<dynamic>();
            foreach (dynamic rule in _policy.Rules)
            {
                if ((int)rule.Direction != Inbound || (int)rule.Action != Allow)
                    continue;

                var protocol = (int)rule.Protocol;
                if (protocol != Tcp && protocol != AnyProtocol)
                    continue;

                if (HasPort((string?)rule.LocalPorts, port))
                    rules.Add(rule);
            }

            return rules;
        }

        // "*" is left out: those rules are tied to a program, not to RDP
        private static bool HasPort(string? ports, int port)
        {
            if (string.IsNullOrEmpty(ports))
                return false;

            foreach (var part in ports.Split(',', StringSplitOptions.TrimEntries))
            {
                var range = part.Split('-');
                if (range.Length == 1 && int.TryParse(range[0], out var single) && single == port)
                    return true;

                if (range.Length == 2 && int.TryParse(range[0], out var low) && int.TryParse(range[1], out var high) && port >= low && port <= high)
                    return true;
            }

            return false;
        }
    }
}
