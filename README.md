# RDP Doorbell

**Your phone asks before anyone reaches your PC.**

Built for home users who need Remote Desktop open to the internet but can't limit it to known IP addresses. RDP Doorbell sits in front of it: when someone connects, your phone gets Approve or Deny. Nobody reaches Windows until you tap Approve.

> **Use this only if you have to.** A VPN, or another way that keeps Remote Desktop off the internet, is safer. If you can use one of those, do.

![Home](docs/screenshots/home.png)

- Works with the normal Remote Desktop app; nothing to install for the person connecting
- Asks through Home Assistant, Telegram or ntfy
- Trusted addresses come straight in; known attackers are kept out with public blocklists
- Logs every attempt

Download **RdpDoorbell-win.msi** from the [latest release](https://github.com/mcknight89/mk.rdp.doorbell/releases/latest) and run it. Windows 10 or 11.

![Who gets asked](docs/screenshots/access.png)
![Activity](docs/screenshots/activity.png)

Blocklists: [Spamhaus DROP](https://www.spamhaus.org/drop/terms/) by The Spamhaus Project, and [IPsum](https://github.com/stamparm/ipsum) (public domain).

## For developers

`build.cmd` builds and runs the tests. The app is also the service: Windows runs `RdpDoorbell.exe --service`.

## Disclaimer

RDP Doorbell is provided as is, with no warranty of any kind. You use it at your own risk. The author takes no responsibility for any break-in, data loss, damage or other harm that comes from using it, or from relying on it to keep your PC safe. Keeping your PC secure is your responsibility.

## Licence

[MIT](LICENSE). The licence says the same: the software comes with no warranty, and the author isn't liable for anything that comes from using it.
