namespace Unclassified.TimeData.Calculations;

/// <summary>
/// The outcome of a calculation's static structural validation (see
/// <see cref="ValueCalculation.Validate"/> and <see cref="ContinuousDurationCalculation.Validate"/>).
/// Validating a proposed edit is a normal, expected branch, so the validation returns a result
/// instead of throwing; the constructor performs the same checks and throws on failure.
/// </summary>
public sealed class CalculationValidationResult
{
	private CalculationValidationResult(bool isValid, string? message)
	{
		IsValid = isValid;
		Message = message;
	}

	/// <summary>
	/// Gets a value indicating whether the validated parameters are structurally valid.
	/// </summary>
	public bool IsValid { get; }

	/// <summary>
	/// Gets a human-readable message describing why validation failed, or <see langword="null"/>
	/// when <see cref="IsValid"/> is <see langword="true"/>.
	/// </summary>
	public string? Message { get; }

	/// <summary>
	/// Gets a successful validation result.
	/// </summary>
	public static CalculationValidationResult Success { get; } = new(true, null);

	/// <summary>
	/// Creates a failed validation result with a human-readable message.
	/// </summary>
	/// <param name="message">The message describing why validation failed.</param>
	/// <returns>A failed validation result carrying the message.</returns>
	public static CalculationValidationResult Failure(string message) => new(false, message);
}
