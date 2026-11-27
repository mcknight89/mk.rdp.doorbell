using System.Security.AccessControl;
using System.Security.Principal;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.service
{
    // the settings hold tokens and the phone code, so only admins and the service may read the folder
    public static class DataFolder
    {
        public static void Lock()
        {
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(true, false);

            foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
            {
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            }

            var folder = new DirectoryInfo(AppPaths.Data);
            folder.Create();
            folder.SetAccessControl(security);
        }
    }
}
