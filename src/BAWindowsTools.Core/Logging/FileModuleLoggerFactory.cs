using System.Text;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Logging;

public sealed class FileModuleLoggerFactory : IModuleLoggerFactory
{
    private readonly string _directory;

    public FileModuleLoggerFactory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    public IModuleLogger Create(string moduleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        var safeName = new string(moduleId
            .Select(character => char.IsLetterOrDigit(character) || character is '.' or '-' or '_'
                ? character
                : '_')
            .ToArray());
        return new FileModuleLogger(Path.Combine(_directory, safeName + ".log"));
    }

    private sealed class FileModuleLogger : IModuleLogger
    {
        private readonly string _path;
        private readonly object _gate = new();

        public FileModuleLogger(string path)
        {
            _path = path;
        }

        public void Info(string message) => Write("INFO", message, exception: null);

        public void Warn(string message) => Write("WARN", message, exception: null);

        public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

        private void Write(string level, string message, Exception? exception)
        {
            try
            {
                var directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var line = $"{DateTimeOffset.Now:O} [{level}] {message}";
                if (exception is not null)
                {
                    line += Environment.NewLine + exception;
                }

                lock (_gate)
                {
                    File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (IOException)
            {
                // Logging must never take the application down.
            }
            catch (UnauthorizedAccessException)
            {
                // Logging must never take the application down.
            }
        }
    }
}
