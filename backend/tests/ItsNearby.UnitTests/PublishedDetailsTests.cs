using ItsNearby.Modules.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.UnitTests;

/// <summary>BUG-098 (LEG-01): who runs the service is published from settings, and never as a placeholder.</summary>
public sealed class PublishedDetailsTests
{
    private static readonly string[] AllPlaceholders =
    [
        "Legal:Operator:LegalName", "Legal:Operator:RegisteredOffice", "Legal:Operator:CompanyNumber",
        "Legal:Operator:CustomerCareEmail", "Legal:Operator:CustomerCarePhone", "Support:Grievances:OfficerName",
        "Support:Grievances:OfficerEmail", "Support:Grievances:OfficerPostalAddress"
    ];

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Production", true)] // whatever the setting says
    [InlineData("Staging", false)]
    public void The_shipped_placeholders_stop_a_start_outside_development(string environment, bool isAllowed)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            Check(new GrievanceOptions(), new OperatorOptions(), environment, isAllowed));

        foreach (var setting in AllPlaceholders) Assert.Contains(setting, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Staging", true)]
    public void A_developer_and_a_test_host_may_start_with_them(string environment, bool isAllowed) =>
        Check(new GrievanceOptions(), new OperatorOptions(), environment, isAllowed);

    [Fact]
    public void Production_starts_once_every_detail_is_given_and_names_the_one_that_is_not()
    {
        var (grievances, company) = Given();
        Check(grievances, company, Environments.Production);

        company.CustomerCareEmail = "care@shop.EXAMPLE";
        var error = Assert.Throws<InvalidOperationException>(() =>
            Check(grievances, company, Environments.Production));

        Assert.Equal("Still a placeholder in Production: Legal:Operator:CustomerCareEmail (BUG-098).", error.Message);
    }

    [Theory]
    [InlineData("1 Test Road, near St.Example School, Bengaluru", false)] // a real address may hold the letters
    [InlineData("Office: to be added", true)]
    [InlineData("company.invalid ", true)]
    public void Only_a_placeholder_s_own_words_or_ending_make_one(string registeredOffice, bool isRefused)
    {
        var (grievances, company) = Given();
        company.RegisteredOffice = registeredOffice;

        var error = Record.Exception(() => Check(grievances, company, Environments.Production));

        Assert.Equal(isRefused, error is InvalidOperationException);
    }

    [Fact]
    public void A_blank_detail_stops_every_start()
    {
        var (grievances, company) = Given();
        grievances.OfficerPostalAddress = " ";

        var error = Assert.Throws<InvalidOperationException>(() =>
            Check(grievances, company, Environments.Development));

        Assert.Equal("Support:Grievances:OfficerPostalAddress is required.", error.Message);
    }

    private static (GrievanceOptions, OperatorOptions) Given() => (
        new GrievanceOptions
        {
            OfficerName = "An Officer", OfficerEmail = "officer@company.test", OfficerPostalAddress = "1 Test Road"
        },
        new OperatorOptions
        {
            LegalName = "Test (OPC) Private Limited", RegisteredOffice = "1 Test Road, Bengaluru",
            CompanyNumber = "U00000KA2027OPC000000", CustomerCareEmail = "care@company.test",
            CustomerCarePhone = "+91 80 0000 0000"
        });

    private static void Check(GrievanceOptions grievances, OperatorOptions company, string environment,
        bool isAllowed = false)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Legal:AllowPlaceholders"] = isAllowed.ToString()
        }).Build();
        PublishedDetails.EnsurePublishable(grievances, company, configuration, new TestHostEnvironment(environment));
    }
}
