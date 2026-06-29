using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Tests for the <see cref="CalculationValidationResult"/> holder.
/// </summary>
[TestClass]
public class CalculationValidationResultShould
{
	[TestMethod]
	public void ReportSuccessWithoutMessage()
	{
		var result = CalculationValidationResult.Success;

		Assert.IsTrue(result.IsValid);
		Assert.IsNull(result.Message);
	}

	[TestMethod]
	public void ReportFailureWithMessage()
	{
		var result = CalculationValidationResult.Failure("the destination grid does not match");

		Assert.IsFalse(result.IsValid);
		Assert.AreEqual("the destination grid does not match", result.Message);
	}
}
