using System.Windows.Threading;

namespace mk.rdp.doorbell.desktop
{
    // saves once typing stops, not on every key
    public class Debounce
    {
        private readonly DispatcherTimer _timer;
        private readonly Func<Task> _action;

        public Debounce(Func<Task> action, TimeSpan? wait = null)
        {
            _action = action;
            _timer = new DispatcherTimer { Interval = wait ?? TimeSpan.FromSeconds(1) };
            _timer.Tick += async (_, _) =>
            {
                _timer.Stop();
                await _action();
            };
        }

        public bool Pending => _timer.IsEnabled;

        public void Poke()
        {
            _timer.Stop();
            _timer.Start();
        }

        // saves straight away if a save was waiting, like when the page is left
        public async Task FlushAsync()
        {
            if (!_timer.IsEnabled)
                return;

            _timer.Stop();
            await _action();
        }
    }
}
