using Microsoft.Extensions.Logging;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Calculations;

/// <summary>
/// Base class holding the common multi-source machinery shared by all calculation kinds. A
/// calculation takes zero or more source time series, runs a host-supplied
/// <see cref="CalculationInstruction"/> over their values, and writes the results into a single
/// destination time series.
/// </summary>
/// <remarks>
/// <para>
/// Calculations are a separate, parallel concept to aggregators: they do not share code or a base
/// class with them and are not a kind of aggregator. They do, however, mirror the aggregators'
/// conventions on purpose: the host creates a calculation with the series instances and all options
/// and then calls <see cref="Initialize"/>; the calculation subscribes to its sources' record
/// notifications, participates in the same notification buffering, can re-run over past data via
/// <see cref="Recalculate"/>, and owns no timer of its own but is driven by the host's clock
/// through <see cref="Tick"/>.
/// </para>
/// <para>
/// A calculation is immutable after creation. Because the set of sources is implied by the chosen
/// instruction, any change is made by disposing and recreating the calculation rather than by
/// in-place patching; there are no setters.
/// </para>
/// </remarks>
public abstract class Calculation : IDisposable
{
	/// <summary>
	/// Initializes a new instance of the <see cref="Calculation"/> class.
	/// </summary>
	/// <param name="sources">The source time series the results are calculated from. May be empty
	///   for a rule that depends only on time.</param>
	/// <param name="destination">The single destination time series the results are written into.</param>
	/// <param name="instruction">The host-supplied rule that turns the source values (and the
	///   target time) into one number, or "nothing".</param>
	/// <param name="triggers">The trigger settings (source triggering, coalescing delay, timer
	///   interval) that determine when a result is produced.</param>
	/// <param name="logger">An optional logger used at warning level to report instruction
	///   failures. When <see langword="null"/>, such failures are silent.</param>
	protected Calculation(
		IReadOnlyList<TimeSeries> sources,
		TimeSeries destination,
		CalculationInstruction instruction,
		CalculationTriggerConfig triggers,
		ILogger? logger)
	{
		Sources = sources;
		Destination = destination;
		Instruction = instruction;
		Triggers = triggers;
		Logger = logger;
	}

	/// <summary>
	/// Gets the source time series the results are calculated from. May be empty.
	/// </summary>
	public IReadOnlyList<TimeSeries> Sources { get; }

	/// <summary>
	/// Gets the single destination time series the results are written into.
	/// </summary>
	public TimeSeries Destination { get; }

	/// <summary>
	/// Gets the host-supplied rule that produces a result number, or "nothing".
	/// </summary>
	public CalculationInstruction Instruction { get; }

	/// <summary>
	/// Gets the trigger settings that determine when a result is produced.
	/// </summary>
	public CalculationTriggerConfig Triggers { get; }

	/// <summary>
	/// Gets the optional logger used to report instruction failures. If unset, failures will be
	/// silent.
	/// </summary>
	protected ILogger? Logger { get; }

	/// <summary>
	/// Initializes the calculation and subscribes to the source series events to process new
	/// records as they arrive. This must be called once before the calculation goes live. It seeds
	/// the current values from the sources' latest records and performs the start-up back-fill or
	/// resume as appropriate.
	/// </summary>
	public abstract void Initialize();

	/// <summary>
	/// Advances the calculation to <paramref name="currentTime"/> on the host's clock. The library
	/// owns no timer; the host calls this whenever its own scheduler fires. The exact semantics
	/// depend on the calculation kind (timer-triggered results, or re-evaluating a time-dependent
	/// condition and refreshing the live running value).
	/// </summary>
	/// <param name="currentTime">The current time, supplied by the host so it stays host-controlled
	///   and testable.</param>
	public abstract void Tick(DateTime currentTime);

	/// <summary>
	/// Rewrites past destination data from <paramref name="fromTime"/> onward with the current
	/// instruction. This is the host-invoked repair path, distinct from the automatic out-of-order
	/// handling of normal live processing.
	/// </summary>
	/// <param name="fromTime">The point in time from which to recalculate.</param>
	public abstract void Recalculate(DateTime fromTime);

	/// <summary>
	/// Unsubscribes from the source series events, finishes the calculation state and releases the
	/// resources used by the calculation.
	/// </summary>
	public abstract void Dispose();
}
