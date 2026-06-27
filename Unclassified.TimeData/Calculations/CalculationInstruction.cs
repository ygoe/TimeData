using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Calculations;

/// <summary>
/// The host-supplied rule that turns a snapshot of the source values (and the target time) into a
/// single result number, or "nothing". The library never looks inside it; it could be a formula
/// interpreter, a lookup table, or anything else. The same shape is used for both
/// <see cref="ValueCalculation"/> and <see cref="ContinuousDurationCalculation"/>.
/// </summary>
/// <param name="targetTime">The time the result is being computed for, in UTC.</param>
/// <param name="sources">Each source's value as of <paramref name="targetTime"/> (carry-forward),
///   keyed by the source series. Each source contributes exactly one value; the keyed value is the
///   source's full record, so a rule may inspect its quality flags and optional minimum/maximum.
///   The mapping is empty for a calculation with no sources (e.g. a time-only rule such as a
///   solar-position formula).</param>
/// <returns>The result value, or <see langword="null"/> for "nothing" (no result for this moment,
///   so the library writes nothing). For a <see cref="ContinuousDurationCalculation"/> the returned
///   number is read as a yes/no condition: zero is false, any non-zero finite number is true, and
///   <see langword="null"/> (or a failure) is unknown.</returns>
/// <remarks>
/// <para>
/// The <paramref name="sources"/> mapping is a snapshot that is only valid for the duration of the
/// call. The implementation may reuse the same instance across calls to avoid per-call allocation,
/// so the rule must not retain a reference to it beyond the call, nor mutate it.
/// </para>
/// <para>
/// <strong>Note to implementers:</strong> To prevent the instruction code to manipulate the cached
/// dictionary of the source values, the reused Dictionary should be wrapped in a ReadOnlyDictionary
/// once and this wrapper is then handed out to the instruction. The internal Dictionary can be
/// updated because the set of sources is immutable and complete for each invocation.
/// </para>
/// </remarks>
public delegate double? CalculationInstruction(DateTime targetTime, IReadOnlyDictionary<TimeSeries, TimeValue> sources);
