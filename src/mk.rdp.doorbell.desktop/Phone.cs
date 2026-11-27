namespace mk.rdp.doorbell.desktop
{
    // a Home Assistant phone, shown as "pixel 10a" for notify.mobile_app_pixel_10a
    public class Phone
    {
        public Phone(string service)
        {
            Service = service;
        }

        public string Service { get; }

        public override string ToString()
        {
            return core.Person.PhoneName(Service);
        }
    }
}
