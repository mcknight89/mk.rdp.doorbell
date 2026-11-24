# RDP Doorbell

**Your phone asks before anyone reaches your PC.**

If Remote Desktop has to be open to the internet, anyone can knock on it. RDP Doorbell sits in front of it. When someone connects, it holds the connection and your phone gets a notification with who's trying. Tap Approve and they get the normal Windows login. Tap Deny, or ignore it, and the PC never sees them.

- Works with the normal Remote Desktop app; nothing to install for the person connecting
- Approves one connection, not a whole network
- Only asks about usernames you've listed, so scanners don't buzz your phone
- Tells you if Remote Desktop is open to the internet some other way, and offers to block it

Early days: the approve flow, phone notifications and settings app are being built.

## For developers

`build.cmd` builds and runs the tests.

MIT licence.
