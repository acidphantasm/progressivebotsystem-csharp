using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using ProgressiveBotSystem.Constants;
using ProgressiveBotSystem.Globals;
using ProgressiveBotSystem.Models;
using Spectre.Console;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;

namespace ProgressiveBotSystem.Utils;

[Injectable(InjectionType.Singleton)]
public class ApbsLogger
{
    private static readonly AsyncLocal<bool> _suppressLogging = new();

    public IDisposable SuppressLogging() => new LoggingScope();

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

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };
    private readonly ConcurrentQueue<BotLogMessage> _botQueue = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly ISptLogger<ApbsLogger> _logger;
    private readonly string _pathToModFolder;
    private readonly ConcurrentQueue<LogMessage> _queue = new();
    private readonly Task _task;

    public ApbsLogger(ISptLogger<ApbsLogger> logger)
    {
        _pathToModFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? throw new InvalidOperationException();
        _logger = logger;
        _task = Task.Run(() => ProcessLogQueue(_cts.Token));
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
        if (_suppressLogging.Value || !ModConfig.Config.Debug.EnableDebugLog)
        {
            return;
        }

        var logFilePath = Path.Combine(_pathToModFolder, "logs", LoggingFolders.Debug + ".txt");

        EnqueueLog(
        new LogMessage
        {
            Timestamp = DateTime.Now,
            Level = "DEBUG",
            FilePath = logFilePath,
            Message = CreateMessage(Logging.Debug, message1, message2, message3, message4, message5, message6, message7, message8)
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
            FilePath = logFilePath,
            Message = CreateMessage(Logging.Warning, message1, message2, message3, message4, message5, message6, message7, message8)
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
            FilePath = logFilePath,
            Message = CreateMessage(Logging.Error, message1, message2, message3, message4, message5, message6, message7, message8)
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
            FilePath = logFilePath,
            Message = CreateMessage(Logging.Success, message1, message2, message3, message4, message5, message6, message7, message8)
        }
        );
    }

    public void Bot(string logFolder, BotLogData botLogData)
    {
        var logFilePath = Path.Combine(_pathToModFolder, "logs", logFolder + ".json");

        EnqueueBotLog(new BotLogMessage
        {
            FilePath = logFilePath,
            Bot = botLogData
        });
    }

    private void EnqueueLog(LogMessage message)
    {
        _queue.Enqueue(message);
    }

    private void EnqueueBotLog(BotLogMessage message)
    {
        _botQueue.Enqueue(message);
    }

    private async Task ProcessLogQueue(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (_queue.TryDequeue(out var message))
            {
                try
                {
                    await File.AppendAllTextAsync(
                    message.FilePath,
                    $"{message.Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{message.Level}] {message.Message}",
                    cancellationToken
                    );
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[APBS] Error writing log: {ex.Message}");
                }
            }

            if (_botQueue.TryDequeue(out var botMessage))
            {
                await WriteBotLog(botMessage, cancellationToken);
            }

            if (_queue.IsEmpty && _botQueue.IsEmpty)
            {
                await Task.Delay(100, cancellationToken);
            }
        }
    }

    private async Task WriteBotLog(BotLogMessage message, CancellationToken cancellationToken)
    {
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

            bots.Add(message.Bot);

            var trimmedBots = bots
                .OrderByDescending(b => b.Timestamp)
                .Take(1000)
                .ToList();

            var output = JsonSerializer.Serialize(trimmedBots, _jsonOptions);

            var tempFilePath = message.FilePath + ".tmp";

            await File.WriteAllTextAsync(tempFilePath, output, cancellationToken);

            File.Move(tempFilePath, message.FilePath, true);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[APBS] Error writing bot log: {ex.Message}");
        }
    }

    public void Shutdown()
    {
        _cts.Cancel();
        _task.Wait();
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
        var messageList = new List<string>
        {
            message1,
            message2,
            message3,
            message4,
            message5,
            message6,
            message7,
            message8
        };

        var messages = string.Empty;
        var textFlag = string.Empty;
        var showInConsole = false;
        var consoleMessage = string.Empty;

        foreach (var message in messageList)
        {
            if (!string.IsNullOrEmpty(message))
            {
                switch (logType)
                {
                    case Logging.Debug:
                        showInConsole = ModConfig.Config.Debug.EnableDebugLog;
                        break;
                    case Logging.Warning:
                        showInConsole = true;
                        break;
                    case Logging.Error:
                        showInConsole = true;
                        break;
                    case Logging.Success:
                        showInConsole = true;
                        break;
                    default:
                        textFlag = "- ";
                        showInConsole = false;
                        break;
                }

                if (showInConsole)
                {
                    consoleMessage += $"{message}";
                }
                messages += $"{textFlag}{message}\n";
            }
        }

        if (!showInConsole)
        {
            return messages;
        }

        switch (logType)
        {
            case Logging.Debug:
                _logger.LogWithColor($"[APBS] {consoleMessage}", Color.Blue, Color.White);
                break;
            case Logging.Warning:
                _logger.LogWithColor($"[APBS] {consoleMessage}", Color.Black, Color.Yellow);
                break;
            case Logging.Error:
                _logger.LogWithColor($"[APBS] {consoleMessage}", Color.White, Color.Red);
                break;
            case Logging.Success:
                _logger.LogWithColor($"[APBS] {consoleMessage}", Color.Green, Color.Default);
                break;
        }

        return messages;
    }
}

public class LogMessage
{
    public DateTime Timestamp { get; set; }
    public required string Level { get; set; }
    public required string Message { get; set; }
    public required string FilePath { get; set; }
}

public class BotLogMessage
{
    public required string FilePath { get; set; }
    public required BotLogData Bot { get; set; }
}
