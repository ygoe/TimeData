using Unclassified.TimeData.Aggregations;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class DownsamplingSourceSelectorShould
{
	[TestMethod]
	public void FindBestSource()
	{
		var selector = new DownsamplingSourceSelector();
		selector.AddSources(
			[
				Duration.Parse("PT1M"),
				Duration.Parse("PT5M"),
				Duration.Parse("PT15M"),
				Duration.Parse("PT1H")
			]);

		var bestInterval = selector.FindBestSourceFor(Duration.Parse("PT5M"));

		Assert.AreEqual(Duration.Parse("PT1M"), bestInterval);

		bestInterval = selector.FindBestSourceFor(Duration.Parse("PT15M"));

		Assert.AreEqual(Duration.Parse("PT5M"), bestInterval);

		bestInterval = selector.FindBestSourceFor(Duration.Parse("PT1H"));

		Assert.AreEqual(Duration.Parse("PT15M"), bestInterval);
	}

	[TestMethod]
	public void NotFindBestSource()
	{
		var selector = new DownsamplingSourceSelector();
		selector.AddSource(Duration.Parse("PT20M"));
		selector.AddSource(Duration.Parse("PT1H"));

		var bestInterval = selector.FindBestSourceFor(Duration.Parse("PT5M"));

		Assert.AreEqual(Duration.Zero, bestInterval);

		bestInterval = selector.FindBestSourceFor(Duration.Parse("PT30M"));

		Assert.AreEqual(Duration.Zero, bestInterval);
	}
}
