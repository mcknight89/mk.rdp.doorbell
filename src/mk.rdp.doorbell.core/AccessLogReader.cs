using System.Text;
using mk.helpers;

namespace mk.rdp.doorbell.core
{
    // reads only new lines; starts over after a rotation
    public class AccessLogReader
    {
        public const int Keep = 2000;

        private readonly string _path;
        private readonly FixedQueue<AccessEntry> _entries = new(Keep);
        private long _position;

        public AccessLogReader(string path)
        {
            _path = path;
        }

        public IReadOnlyCollection<AccessEntry> Entries => _entries;

        // true when anything new came in
        public bool Update()
        {
            if (!File.Exists(_path))
                return Reset();

            using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length < _position)
                Reset();

            if (file.Length == _position)
                return false;

            file.Position = _position;
            var bytes = new byte[file.Length - _position];
            file.ReadExactly(bytes);

            // a half-written last line waits for the next read
            var end = Array.LastIndexOf(bytes, (byte)'\n');
            if (end < 0)
                return false;

            foreach (var line in Encoding.UTF8.GetString(bytes, 0, end).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (AccessLog.ParseLine(line.TrimEnd('\r')) is AccessEntry entry)
                    _entries.Enqueue(entry);
            }

            _position += end + 1;
            return true;
        }

        private bool Reset()
        {
            var had = _entries.Count > 0 || _position > 0;
            _entries.Clear();
            _position = 0;
            return had;
        }
    }
}
