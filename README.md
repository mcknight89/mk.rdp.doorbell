# RDP Doorbell

**Your phone asks before anyone reaches your PC.**

If Remote Desktop has to be open to the internet, anyone can knock on it. RDP Doorbell sits in front of it. When someone connects, it holds the connection and your phone gets a notification with who's trying. Tap Approve and they get the normal Windows login. Tap Deny, or ignore it, and the PC never sees them.

- Works with the normal Remote Desktop app; nothing to install for the person connecting
- Approves one connection, not a whole network
- Only asks about usernames you've listed, so scanners don't buzz your phone
- Tells you if Remote Desktop is open to the internet some other way, and offers to block it
- Keeps a log of every attempt: who, from where, and whether they got in

Early days: the gateway holds, approves and passes connections through, but approvals are faked for now. Phone notifications and the settings app are being built.

## For developers

`build.cmd` builds and runs the tests.

The gateway is `src\mk.rdp.doorbell.service` (`RdpDoorbell.Service.exe`), a Windows service. Its settings are in `appsettings.json` next to it: the port to listen on, where the real Remote Desktop is, and the usernames to ask about. The access log is one JSON line per attempt in `C:\ProgramData\RDP Doorbell\access.log`.

MIT licence.
