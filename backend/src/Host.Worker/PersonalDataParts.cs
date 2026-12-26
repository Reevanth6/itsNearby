using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Engagement;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Support;

namespace ItsNearby.Worker;

/// <summary>
/// Every module's part of the file a person downloads (ID-05.3; ST-115 design §4), in the file's order. A module that
/// starts to hold something about a person adds its part here; <c>PersonalDataPartsTests</c> knows the whole list, and
/// <c>PersonalDataCoverageTests</c> fails for a column that names a person and is in no part.
/// </summary>
public static class PersonalDataParts
{
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        IdentityModule.RegisterPersonalData(services);
        EngagementModule.RegisterPersonalData(services);
        ProviderModule.RegisterPersonalData(services, configuration);
        CatalogModule.RegisterPersonalData(services);
        MediaModule.RegisterPersonalData(services);
        SupportModule.RegisterPersonalData(services, configuration);
        AdminModule.RegisterPersonalData(services);
    }
}
