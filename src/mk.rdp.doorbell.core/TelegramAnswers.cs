namespace mk.rdp.doorbell.core
{
    public record TelegramTap(string Data, long From, string CallbackId);

    // Telegram lets only one reader poll a bot at a time, so every waiting prompt shares this one reader
    public class TelegramAnswers
    {
        private readonly TelegramBot _bot;
        private readonly List<Waiter> _waiters = [];
        private long _offset;
        private bool _polling;

        public TelegramAnswers(TelegramBot bot)
        {
            _bot = bot;
        }

        public async Task<TelegramTap> WaitAsync(Func<TelegramTap, bool> matches, CancellationToken token)
        {
            var waiter = new Waiter(matches);
            lock (_waiters)
            {
                _waiters.Add(waiter);
                if (!_polling)
                {
                    _polling = true;
                    _ = PollAsync();
                }
            }

            try
            {
                return await waiter.Tap.Task.WaitAsync(token);
            }
            finally
            {
                lock (_waiters)
                    _waiters.Remove(waiter);
            }
        }

        private async Task PollAsync()
        {
            while (true)
            {
                lock (_waiters)
                {
                    if (_waiters.Count == 0)
                    {
                        _polling = false;
                        return;
                    }
                }

                try
                {
                    foreach (var update in await _bot.GetUpdatesAsync(_offset, 10, "callback_query", CancellationToken.None))
                    {
                        _offset = update.GetProperty("update_id").GetInt64() + 1;
                        if (!update.TryGetProperty("callback_query", out var callback))
                            continue;

                        var tap = new TelegramTap(
                            callback.TryGetProperty("data", out var data) ? data.GetString() ?? "" : "",
                            callback.GetProperty("from").GetProperty("id").GetInt64(),
                            callback.GetProperty("id").GetString()!);

                        lock (_waiters)
                            _waiters.FirstOrDefault(x => x.Matches(tap))?.Tap.TrySetResult(tap);
                    }
                }
                catch (Exception e)
                {
                    // one bad poll fails everyone waiting; they each count as "couldn't reach the phone"
                    lock (_waiters)
                    {
                        foreach (var waiter in _waiters)
                            waiter.Tap.TrySetException(e);

                        _polling = false;
                    }

                    return;
                }
            }
        }

        private class Waiter
        {
            public Waiter(Func<TelegramTap, bool> matches)
            {
                Matches = matches;
            }

            public Func<TelegramTap, bool> Matches { get; }

            public TaskCompletionSource<TelegramTap> Tap { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
