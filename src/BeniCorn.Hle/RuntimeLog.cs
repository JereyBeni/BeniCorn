namespace BeniCorn.Hle;

public enum RuntimeLogLevel { Trace, Information, Warning, Error }
public sealed record RuntimeLogEvent(DateTimeOffset Timestamp, RuntimeLogLevel Level, string Category, string Message, Exception? Exception = null);

public sealed class RuntimeLog
{
    public event EventHandler<RuntimeLogEvent>? Written;
    public void Trace(string category, string message) => Write(RuntimeLogLevel.Trace, category, message);
    public void Info(string category, string message) => Write(RuntimeLogLevel.Information, category, message);
    public void Warn(string category, string message) => Write(RuntimeLogLevel.Warning, category, message);
    public void Error(string category, string message, Exception? exception = null) =>
        Written?.Invoke(this, new RuntimeLogEvent(DateTimeOffset.UtcNow, RuntimeLogLevel.Error, category, message, exception));
    private void Write(RuntimeLogLevel level, string category, string message) =>
        Written?.Invoke(this, new RuntimeLogEvent(DateTimeOffset.UtcNow, level, category, message));
}
