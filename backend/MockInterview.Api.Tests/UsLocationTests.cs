using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

public class UsLocationTests
{
    [Theory]
    [InlineData("United States")]
    [InlineData("US")]
    [InlineData("US-Remote")]
    [InlineData("Remote (U.S.)")]
    [InlineData("Remote in the US")]
    [InlineData("US / Canada")] // explicit United States wins
    [InlineData("Remote - USA or Canada")]
    [InlineData("San Francisco, CA")]
    [InlineData("Chicago, IL; New York, NY; San Francisco, CA")]
    [InlineData("Chicago, Illinois")]
    [InlineData("Indianapolis, IN")]
    [InlineData("Dublin, OH")]
    [InlineData("Berlin, CT")]
    [InlineData("Albuquerque, New Mexico")]
    [InlineData("Atlanta, Georgia")]
    [InlineData("New York, NY (HQ)")]
    [InlineData("Washington, D.C.")]
    [InlineData("Remote - CA")]
    [InlineData("NYC-Privy")]
    [InlineData("SF")]
    [InlineData("san francisco")]
    [InlineData("Seattle, WA; London, United Kingdom")] // open in either place
    [InlineData("Remote")]
    [InlineData("Hybrid")]
    [InlineData("Fully Remote")]
    [InlineData("Remote / Hybrid")]
    public void Recognizes_us_locations(string location) => Assert.True(UsLocation.IsUs(location));

    [Theory]
    [InlineData("Hyderabad, IN, India")]
    [InlineData("Hyderabad, IN")]
    [InlineData("Bengaluru")]
    [InlineData("Berlin, DE")]
    [InlineData("Tel Aviv, IL")]
    [InlineData("Toronto, CA")]
    [InlineData("Toronto, ON")]
    [InlineData("Bogotá, CO")]
    [InlineData("London")]
    [InlineData("London, UK")]
    [InlineData("Dublin")]
    [InlineData("Mexico City, Mexico")]
    [InlineData("San José, Costa Rica")]
    [InlineData("Sydney Or Melbourne")]
    [InlineData("SYDNEY OR MELBOURNE")]
    [InlineData("Remote - EMEA")]
    [InlineData("Remote (Canada)")]
    [InlineData("Remote; Canada")]
    [InlineData("Join us in Paris")]
    [InlineData("LOCATION")]
    [InlineData("N/A")]
    [InlineData("")]
    public void Excludes_everything_else(string location) => Assert.False(UsLocation.IsUs(location));
}
