using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Analytics;
using ItsNearby.Modules.Billing;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Engagement;
using ItsNearby.Modules.Entitlements;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Notifications;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Support;
using ItsNearby.Modules.Taxonomy;
using ItsNearby.Modules.Trust;

namespace ItsNearby.Api;

/// <summary>Explicit list of modules hosted by the API (03 §1.3). Add new modules here.</summary>
public static class ModuleCatalog
{
    public static IReadOnlyList<IModule> All { get; } =
    [
        new IdentityModule(), new ProviderModule(), new TaxonomyModule(), new CatalogModule(),
        new MediaModule(), new SearchModule(), new TrustModule(), new EngagementModule(),
        new NotificationsModule(), new AnalyticsModule(), new EntitlementsModule(), new AdminModule(),
        new BillingModule(), new SupportModule()
    ];
}
