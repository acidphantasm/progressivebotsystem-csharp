using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using Spectre.Console;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;

namespace ProgressiveBotSystem.Utils;

[Injectable(InjectionType.Singleton)]
public class ApbsLogger : IDisposable, IAsyncDisposable
{
    private static readonly AsyncLocal<bool> _suppressLogging = new();

    private static readonly JsonSerializerOptions _jsonOptions = new();
    internal static readonly SemaphoreSlim _botLogFileLock = new(1, 1);
    private readonly Channel<BotLogMessage> _botQueue = Channel.CreateUnbounded<BotLogMessage>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false }
    );
    private readonly Task _botTask;
    private readonly Lock _failureLock = new();
    private readonly Dictionary<string, DateTime> _lastFailures = new();
    private readonly ISptLogger<ApbsLogger> _logger;
    private readonly string _pathToModFolder;
    private readonly Channel<LogMessage> _queue = Channel.CreateUnbounded<LogMessage>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false }
    );
    private readonly CancellationTokenRegistration _shutdownRegistration;
    private readonly List<LogMessage> _startupDebug = [];
    private readonly Lock _startupLock = new();
    private readonly Task _task;

    public ApbsLogger(ISptLogger<ApbsLogger> logger, IHostApplicationLifetime? applicationLifetime = null)
    {
        _pathToModFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? throw new InvalidOperationException();
        _logger = logger;
        InitializeTextLogs();
        _task = Task.Run(ProcessLogQueue);
        _botTask = Task.Run(ProcessBotLogQueue);
        _shutdownRegistration = applicationLifetime?.ApplicationStopping.Register(Shutdown) ?? default;
    }

    public async ValueTask DisposeAsync()
    {
        await ShutdownAsync();
    }

    public void Dispose()
    {
        Shutdown();
    }

    public IDisposable SuppressLogging()
    {
        return new LoggingScope();
    }

    private void InitializeTextLogs()
    {
        var version = new ModMetadata().Version;
        foreach (
            var (folder, label) in new[]
            {
                (LoggingFolders.Debug, "Debug"),
                (LoggingFolders.Warning, "Warning"),
                (LoggingFolders.Error, "Error"),
                (LoggingFolders.Success, "Success"),
            }
        )
        {
            var path = Path.Combine(_pathToModFolder, "logs", folder + ".txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, $"{label} Log Start - Acid's Progressive Bot System - Version: {version}\n");
            }
            catch (Exception ex)
            {
                ReportFailure(path, ex);
            }
        }
    }

    public void Debug(
        string message1,
        string message2 = "",
        string message3 = "",
        string message4 = "",
        string message5 = "",
        string message6 = "",
        string message7 = "",
        string message8 = ""
    )
    {
        if (_suppressLogging.Value || ModConfig.Config?.Debug.EnableDebugLog == false)
        {
            return;
        }

        var logFilePath = Path.Combine(_pathToModFolder, "logs", LoggingFolders.Debug + ".txt");

        EnqueueLog(
            new LogMessage
            {
                Timestamp = DateTime.Now,
                Level = "DEBUG",
                LogType = Logging.Debug,
                ConsoleMessage = string.Concat(message1, message2, message3, message4, message5, message6, message7, message8),
                FilePath = logFilePath,
                Message = CreateMessage(Logging.Debug, message1, message2, message3, message4, message5, message6, message7, message8),
            }
        );
    }

    public void Warning(
        string message1,
        string message2 = "",
        string message3 = "",
        string message4 = "",
        string message5 = "",
        string message6 = "",
        string message7 = "",
        string message8 = ""
    )
    {
        if (_suppressLogging.Value)
        {
            return;
        }

        var logFilePath = Path.Combine(_pathToModFolder, "logs", LoggingFolders.Warning + ".txt");

        EnqueueLog(
            new LogMessage
            {
                Timestamp = DateTime.Now,
                Level = "WARNING",
                LogType = Logging.Warning,
                ConsoleMessage = string.Concat(message1, message2, message3, message4, message5, message6, message7, message8),
                FilePath = logFilePath,
                Message = CreateMessage(Logging.Warning, message1, message2, message3, message4, message5, message6, message7, message8),
            }
        );
    }

    public void Error(
        string message1,
        string message2 = "",
        string message3 = "",
        string message4 = "",
        string message5 = "",
        string message6 = "",
        string message7 = "",
        string message8 = ""
    )
    {
        if (_suppressLogging.Value)
        {
            return;
        }

        var logFilePath = Path.Combine(_pathToModFolder, "logs", LoggingFolders.Error + ".txt");

        EnqueueLog(
            new LogMessage
            {
                Timestamp = DateTime.Now,
                Level = "ERROR",
                LogType = Logging.Error,
                ConsoleMessage = string.Concat(message1, message2, message3, message4, message5, message6, message7, message8),
                FilePath = logFilePath,
                Message = CreateMessage(Logging.Error, message1, message2, message3, message4, message5, message6, message7, message8),
            }
        );
    }

    public void Success(
        string message1,
        string message2 = "",
        string message3 = "",
        string message4 = "",
        string message5 = "",
        string message6 = "",
        string message7 = "",
        string message8 = ""
    )
    {
        if (_suppressLogging.Value)
        {
            return;
        }

        var logFilePath = Path.Combine(_pathToModFolder, "logs", LoggingFolders.Success + ".txt");

        EnqueueLog(
            new LogMessage
            {
                Timestamp = DateTime.Now,
                Level = "SUCCESS",
                LogType = Logging.Success,
                ConsoleMessage = string.Concat(message1, message2, message3, message4, message5, message6, message7, message8),
                FilePath = logFilePath,
                Message = CreateMessage(Logging.Success, message1, message2, message3, message4, message5, message6, message7, message8),
            }
        );
    }

    public void Bot(string logFolder, BotLogData botLogData)
    {
        var logFilePath = Path.Combine(_pathToModFolder, "logs", logFolder + ".json");

        EnqueueBotLog(new BotLogMessage { FilePath = logFilePath, Bot = botLogData });
    }

    private void EnqueueLog(LogMessage message)
    {
        lock (_startupLock)
        {
            if (message.LogType == Logging.Debug)
            {
                if (ModConfig.Config is null)
                {
                    _startupDebug.Add(message);
                    return;
                }
                if (!ModConfig.Config.Debug.EnableDebugLog)
                {
                    return;
                }
            }
            _queue.Writer.TryWrite(message);
        }
    }

    public void FlushStartupDebug()
    {
        lock (_startupLock)
        {
            if (ModConfig.Config?.Debug.EnableDebugLog == true)
            {
                foreach (var message in _startupDebug)
                {
                    _queue.Writer.TryWrite(message);
                }
            }
            _startupDebug.Clear();
        }
    }

    private void EnqueueBotLog(BotLogMessage message)
    {
        _botQueue.Writer.TryWrite(message);
    }

    private async Task ProcessLogQueue()
    {
        var writers = new Dictionary<string, StreamWriter>();
        var batch = new List<LogMessage>(256);
        try
        {
            while (await _queue.Reader.WaitToReadAsync())
            {
                // Coalesce short bursts while keeping individual console messages and queue order.
                await Task.Delay(25);
                batch.Clear();
                while (batch.Count < 256 && _queue.Reader.TryRead(out var message))
                {
                    batch.Add(message);
                    try
                    {
                        WriteConsole(message);
                    }
                    catch (Exception ex)
                    {
                        ReportFailure("console", ex);
                    }
                }

                foreach (var group in batch.GroupBy(message => message.FilePath))
                {
                    var output = new StringBuilder();
                    foreach (var message in group)
                    {
                        output.Append(
                            CultureInfo.InvariantCulture,
                            $"{message.Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{message.Level}] {message.Message}"
                        );
                    }
                    await WriteBatch(writers, group.Key, output.ToString());
                }
            }
        }
        finally
        {
            foreach (var (path, writer) in writers)
            {
                try
                {
                    await writer.DisposeAsync();
                }
                catch (Exception ex)
                {
                    ReportFailure(path, ex);
                }
            }
        }
    }

    private async Task WriteBatch(Dictionary<string, StreamWriter> writers, string path, string output)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (!writers.TryGetValue(path, out var writer))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    writer = new StreamWriter(
                        new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read, 65536, FileOptions.Asynchronous),
                        new UTF8Encoding(false),
                        65536
                    );
                    writers[path] = writer;
                }

                await writer.WriteAsync(output);
                await writer.FlushAsync();
                return;
            }
            catch (Exception ex)
            {
                if (writers.Remove(path, out var writer))
                {
                    try
                    {
                        await writer.DisposeAsync();
                    }
                    catch
                    {
                        // The failed writer must not prevent reopening the file on the next attempt.
                    }
                }

                if (attempt == 2)
                {
                    ReportFailure(path, ex);
                    return;
                }
                await Task.Delay(50 * (attempt + 1));
            }
        }
    }

    private void ReportFailure(string destination, Exception exception)
    {
        lock (_failureLock)
        {
            var now = DateTime.UtcNow;
            if (_lastFailures.TryGetValue(destination, out var previous) && now - previous < TimeSpan.FromSeconds(30))
            {
                return;
            }
            _lastFailures[destination] = now;
        }

        try
        {
            Console.WriteLine(
                $"[APBS] Unable to write log output to {destination}: {exception.Message}. Failed output may be missing; repeated failures are reported at most every 30 seconds per destination."
            );
        }
        catch
        {
            // Reporting a logger failure must not stop the background writer.
        }
    }

    private async Task ProcessBotLogQueue()
    {
        while (await _botQueue.Reader.WaitToReadAsync())
        {
            var pending = new List<BotLogMessage>();
            var stopwatch = Stopwatch.StartNew();
            while (true)
            {
                while (_botQueue.Reader.TryRead(out var message))
                {
                    pending.Add(message);
                }

                var remaining = TimeSpan.FromSeconds(5) - stopwatch.Elapsed;
                if (remaining <= TimeSpan.Zero || _botQueue.Reader.Completion.IsCompleted)
                {
                    break;
                }

                using var timeout = new CancellationTokenSource(remaining < TimeSpan.FromSeconds(2) ? remaining : TimeSpan.FromSeconds(2));
                try
                {
                    if (!await _botQueue.Reader.WaitToReadAsync(timeout.Token))
                    {
                        break;
                    }
                }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested)
                {
                    break;
                }
            }

            foreach (var group in pending.GroupBy(message => message.FilePath))
            {
                await WriteBotLog(group.ToList(), CancellationToken.None);
            }
        }
    }

    private async Task WriteBotLog(IReadOnlyList<BotLogMessage> messages, CancellationToken cancellationToken)
    {
        var message = messages[0];
        await _botLogFileLock.WaitAsync(cancellationToken);
        try
        {
            List<BotLogData> bots;

            if (File.Exists(message.FilePath))
            {
                var json = await File.ReadAllTextAsync(message.FilePath, cancellationToken);

                bots = string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<BotLogData>>(json, _jsonOptions) ?? [];
            }
            else
            {
                bots = [];
            }

            bots.AddRange(messages.Select(entry => entry.Bot));

            var trimmedBots = bots.OrderByDescending(b => b.Timestamp).Take(10000).ToList();

            var output = JsonSerializer.Serialize(trimmedBots, _jsonOptions);

            var tempFilePath = message.FilePath + ".tmp";

            await File.WriteAllTextAsync(tempFilePath, output, cancellationToken);

            if (File.Exists(message.FilePath))
            {
                File.Replace(tempFilePath, message.FilePath, null);
            }
            else
            {
                File.Move(tempFilePath, message.FilePath);
            }
        }
        catch (Exception ex)
        {
            ReportFailure(message.FilePath, ex);
        }
        finally
        {
            _botLogFileLock.Release();
        }
    }

    private void Shutdown()
    {
        ShutdownAsync().GetAwaiter().GetResult();
    }

    private async Task ShutdownAsync()
    {
        _queue.Writer.TryComplete();
        _botQueue.Writer.TryComplete();
        await Task.WhenAll(_task, _botTask);
        _shutdownRegistration.Unregister();
    }

    private string CreateMessage(
        string logType,
        string message1,
        string message2 = "",
        string message3 = "",
        string message4 = "",
        string message5 = "",
        string message6 = "",
        string message7 = "",
        string message8 = ""
    )
    {
        var messages = new StringBuilder();
        foreach (var message in new[] { message1, message2, message3, message4, message5, message6, message7, message8 })
        {
            if (!string.IsNullOrEmpty(message))
            {
                messages.Append(message).Append('\n');
            }
        }
        return messages.ToString();
    }

    private void WriteConsole(LogMessage message)
    {
        if (string.IsNullOrEmpty(message.ConsoleMessage))
        {
            return;
        }

        switch (message.LogType)
        {
            case Logging.Debug:
                _logger.LogWithColor($"[APBS] {message.ConsoleMessage}", Color.Blue, Color.White);
                break;
            case Logging.Warning:
                _logger.LogWithColor($"[APBS] {message.ConsoleMessage}", Color.Black, Color.Yellow);
                break;
            case Logging.Error:
                _logger.LogWithColor($"[APBS] {message.ConsoleMessage}", Color.White, Color.Red);
                break;
            case Logging.Success:
                _logger.LogWithColor($"[APBS] {message.ConsoleMessage}", Color.Green, Color.Default);
                break;
        }
    }

    private sealed class LoggingScope : IDisposable
    {
        private readonly bool _previous = _suppressLogging.Value;

        public LoggingScope()
        {
            _suppressLogging.Value = true;
        }

        public void Dispose()
        {
            _suppressLogging.Value = _previous;
        }
    }
}

public class LogMessage
{
    public string LogType { get; init; } = string.Empty;
    public string ConsoleMessage { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; }
    public required string Level { get; init; }
    public required string Message { get; init; }
    public required string FilePath { get; init; }
}

public class BotLogMessage
{
    public required string FilePath { get; init; }
    public required BotLogData Bot { get; init; }
}
