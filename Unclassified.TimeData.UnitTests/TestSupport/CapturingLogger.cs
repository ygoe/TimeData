using Microsoft.Extensions.Logging;

namespace Unclassified.TimeData.UnitTests.TestSupport;

/// <summary>
/// An <see cref="ILogger"/> that records every log call so tests can assert using a logger. It is
/// always enabled for all levels and uses a no-op scope.
/// </summary>
internal sealed class CapturingLogger : ILogger
{
	/// <summary>
	/// Gets the recorded log entries, in the order they were logged.
	/// </summary>
	public List<(LogLevel Level, string Message)> Entries { get; } = [];

	/// <summary>
	/// Gets a value indicating whether at least one entry was logged at <see cref="LogLevel.Warning"/>.
	/// </summary>
	public bool HasWarning => Entries.Any(e => e.Level == LogLevel.Warning);

	public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(
		LogLevel logLevel,
		EventId eventId,
		TState state,
		Exception? exception,
		Func<TState, Exception?, string> formatter)
	{
		Entries.Add((logLevel, formatter(state, exception)));
	}

	private sealed class NullScope : IDisposable
	{
		public static readonly NullScope Instance = new();

		public void Dispose()
		{
		}
	}
}
