using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Names the localities a branch's answers carry by id (ST-053 §33.8 M2): the editor can't name a saved choice
/// otherwise, since API-20.7 only searches. Both languages, so no answer depends on a <c>lang</c> parameter. A
/// locality the gazetteer no longer holds is left unnamed, as the public profile leaves it out.
/// </summary>
public static class BranchLocalityNames
{
    public static ProviderBranchDto Named(ProviderBranchDto branch, SearchVocabulary vocabulary) =>
        branch with
        {
            Locality = NameOf(branch.LocalityId, vocabulary),
            ServiceAreas = branch.ServiceAreas.Select(area => Named(area, vocabulary)).ToList()
        };

    public static BranchServiceAreasDto Named(BranchServiceAreasDto answer, SearchVocabulary vocabulary) =>
        answer with { Areas = answer.Areas.Select(area => Named(area, vocabulary)).ToList() };

    public static BranchPublicationDto Named(BranchPublicationDto answer, SearchVocabulary vocabulary) =>
        answer with { Branch = Named(answer.Branch, vocabulary) };

    private static ServiceAreaDto Named(ServiceAreaDto area, SearchVocabulary vocabulary) =>
        area with
        {
            Localities = area.LocalityIds?.Select(id => NameOf(id, vocabulary)).OfType<LocalityNameDto>().ToList(),
            AroundLocality = NameOf(area.AroundLocalityId, vocabulary)
        };

    private static LocalityNameDto? NameOf(Guid? localityId, SearchVocabulary vocabulary)
    {
        if (localityId is not { } id) return null;
        var locality = vocabulary.Localities.FirstOrDefault(candidate => candidate.Id == id);
        return locality is null ? null : new LocalityNameDto(locality.Id, locality.NameEn, locality.NameKn);
    }
}
