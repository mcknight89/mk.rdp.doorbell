namespace mk.rdp.doorbell.desktop
{
    public interface IPage
    {
        // called when the page is shown and every few seconds while it is
        void Refresh();
    }
}
