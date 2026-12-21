using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-053 slice c (§33.8 M2): a branch's answers name the localities they hold by id.</summary>
public sealed class BranchLocalityNamesTests
{
    private static readonly Guid Koramangala = Guid.NewGuid();
    private static readonly Guid Jayanagar = Guid.NewGuid();
    private static readonly Guid Gone = Guid.NewGuid();

    private static readonly SearchVocabulary Vocabulary = new([],
        [Locality(Koramangala, "Koramangala", "ಕೋರಮಂಗಲ"), Locality(Jayanagar, "Jayanagar", null)], [],
        new CategoryFreshness(TimeSpan.FromDays(1), TimeSpan.FromDays(1), TimeSpan.FromDays(1)));

    private static VocabularyLocality Locality(Guid id, string name, string? nameKn) =>
        new(id, name, nameKn, [], 12.9, 77.6, IsPriorityNeighborhood: false, BreadthRank: 0);

    private static ProviderBranchDto Branch(Guid? localityId, params ServiceAreaDto[] areas) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Ravi Plumbing", null, "SERVICE_AREA_ONLY", "DRAFT", null, localityId,
            null, null, null, null, false, null, null, areas, [], [], [], null, "none", 1);

    [Fact]
    public void Names_the_branchs_locality_and_each_areas_localities_in_both_languages()
    {
        var named = BranchLocalityNames.Named(Branch(Koramangala,
            new ServiceAreaDto("LOCALITIES", null, [Jayanagar, Koramangala], null),
            new ServiceAreaDto("RADIUS", 3, null, Koramangala)), Vocabulary);

        Assert.Equal(new LocalityNameDto(Koramangala, "Koramangala", "ಕೋರಮಂಗಲ"), named.Locality);
        Assert.Equal([new LocalityNameDto(Jayanagar, "Jayanagar", null),
            new LocalityNameDto(Koramangala, "Koramangala", "ಕೋರಮಂಗಲ")], named.ServiceAreas[0].Localities!);
        Assert.Null(named.ServiceAreas[0].AroundLocality);
        Assert.Null(named.ServiceAreas[1].Localities);
        Assert.Equal(Koramangala, named.ServiceAreas[1].AroundLocality!.Id);
    }

    [Fact]
    public void Leaves_out_a_locality_the_gazetteer_no_longer_holds_and_names_none_when_there_is_none()
    {
        var named = BranchLocalityNames.Named(Branch(Gone,
            new ServiceAreaDto("LOCALITIES", null, [Gone, Jayanagar], null)), Vocabulary);
        var none = BranchLocalityNames.Named(Branch(null), Vocabulary);

        Assert.Null(named.Locality);
        Assert.Equal([Jayanagar], named.ServiceAreas[0].Localities!.Select(locality => locality.Id));
        Assert.Null(none.Locality);
    }

    [Fact]
    public void Names_the_areas_of_a_service_area_answer_and_the_branch_of_a_publication()
    {
        var areas = BranchLocalityNames.Named(new BranchServiceAreasDto(
            [new ServiceAreaDto("RADIUS", 3, null, Jayanagar)], new CoverageSummaryDto(false, 28), 2), Vocabulary);
        var published = BranchLocalityNames.Named(new BranchPublicationDto(Branch(Jayanagar), []), Vocabulary);

        Assert.Equal("Jayanagar", areas.Areas[0].AroundLocality!.Name);
        Assert.Equal("Jayanagar", published.Branch.Locality!.Name);
    }
}
