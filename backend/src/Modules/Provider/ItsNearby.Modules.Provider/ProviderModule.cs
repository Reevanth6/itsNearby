using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Provider.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Provider registry: businesses, branches, claims, verification, hours, live status, service areas (PROV-01..07,
/// 03 §3.2, API-40.x): the public profiles (ST-040, API-21.1, API-21.4), with category and locality names from
/// Taxonomy's contract (ARC-02.1), business drafts and claims (ST-050), and branches (ST-051).
/// </summary>
public sealed class ProviderModule : IModule
{
    public string Schema => "provider";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ClosedCategories>() // ST-064: the categories no business can enter yet
            .AddSingleton<ProfileStore>().AddSingleton<BusinessDraftService>().AddSingleton<ClaimService>()
            .AddSingleton<DuplicateCheckLimiter>().AddSingleton<ClaimEvidenceService>()
            // Checked at startup, like the other secrets (ARC-08.2): a host with a missing or bad key doesn't start.
            .AddFieldEncryptor(configuration)
            .AddSingleton(ClaimReviewOptions.From(configuration)).AddSingleton<ClaimEvidenceDependencies>()
            .AddSingleton<ClaimFollowUpService>().AddSingleton<ClaimAudit>().AddSingleton<ClaimEvidenceRemoval>()
            .AddSingleton<ClaimListingDraftService>() // ST-119: PROV-02.1
            .AddSingleton<SitemapBranchStore>()
            .AddSingleton<VerificationQueue>().AddSingleton<VerificationCaseReader>()
            .AddSingleton<EvidenceViewerDependencies>().AddSingleton<EvidenceViewer>()
            .AddSingleton<DecisionDependencies>().AddSingleton<VerificationDecider>()
            .AddSingleton(ShopLocationOptions.From(configuration)).AddSingleton<ProviderScope>()
            .AddSingleton<IProviderOnboarding, ProviderOnboarding>()
            .AddSingleton<IGeocodeQuota, GeocodeQuota>().AddSingleton<AddressGeocoder>()
            .AddSingleton<PrivateAddresses>().AddSingleton<BranchEventWriter>().AddSingleton<BranchWriters>()
            .AddSingleton<BranchRecorders>().AddSingleton<BranchDependencies>().AddSingleton<BranchAccess>()
            .AddSingleton<BranchService>().AddSingleton<AddressLookup>()
            .AddSingleton<BranchListSources>().AddSingleton<BranchListService>() // ST-053: API-40.6b
            .AddSingleton<BranchPreviewSources>().AddSingleton<BranchPreviewService>() // ST-053: the preview
            .AddSingleton(ServiceAreaOptions.From(configuration)).AddSingleton<ServiceAreaDependencies>()
            .AddSingleton<ServiceAreaService>()
            .AddSingleton(BranchContactOptions.From(configuration)).AddSingleton<BranchContactDependencies>()
            .AddSingleton<BranchContactService>()
            .AddSingleton<BranchPublicationDependencies>().AddSingleton<BranchPublicationService>()
            .AddSingleton<CaseEscalation>().AddSingleton<ClaimLinking>()
            .AddSingleton<StaffEvidenceDeletion>()
            .AddSingleton<BranchReviewQueue>().AddSingleton<BranchReviewDependencies>()
            .AddSingleton<BranchReviewDecider>()
            // ST-053 slice a2: hours, special hours, live status and the business's operational status.
            .AddSingleton(ProviderDashboardOptions.From(configuration)).AddSingleton<BranchScheduleDependencies>()
            .AddSingleton<BranchHoursService>().AddSingleton<SpecialHoursService>().AddSingleton<LiveStatusService>()
            .AddSingleton<BranchScheduleReadService>()
            .AddSingleton<OperationalStatusRecorders>().AddSingleton<OperationalStatusDependencies>()
            .AddSingleton<OperationalStatusService>()
            // ST-053 slice b0: the business for everyone who runs it (API-40.1, API-40.4; DEC-055).
            .AddSingleton<BusinessProfileDependencies>().AddSingleton<BusinessProfileService>()
            // ST-053 slice b0b: the staff review of renames (design §21.3, DEC-055).
            .AddSingleton<BusinessRenameQueue>().AddSingleton<BusinessRenameDependencies>()
            .AddSingleton<BusinessRenameDecider>().AddSingleton<StaffActors>()
            // ST-121: the staff review of businesses' links (DEC-107).
            .AddSingleton<BusinessWebsiteQueue>().AddSingleton<BusinessWebsiteDependencies>()
            .AddSingleton<BusinessWebsiteDecider>()
            // ST-081 slice 2: staff suspend and reinstate (API-90.14).
            .AddSingleton<BusinessParties>()
            .AddSingleton<IBusinessParties>(services => services.GetRequiredService<BusinessParties>())
            .AddSingleton<EnforcementDependencies>()
            .AddSingleton<EnforcementService>().AddSingleton<BusinessLookupDependencies>()
            .AddSingleton<BusinessLookup>().AddSingleton<IUserBusinesses, UserBusinesses>()
            // ST-115: what closing an account does to the person's businesses.
            .AddSingleton<IAccountClosurePreview, AccountClosurePreview>();
        ContactViewers.Register(services, configuration);
        RegisterBranchAvailability(services);
        RegisterBranchCards(services);
    }

    /// <summary>
    /// The branch reads search uses (ST-040 slice 2): the API's cards (<see cref="RegisterBranchCards"/>) and the
    /// availability the worker's writers store, which the worker registers alone, with no endpoints.
    /// </summary>
    public static void RegisterBranchAvailability(IServiceCollection services) =>
        services.AddSingleton<IBranchAvailabilitySource, BranchAvailabilityReader>();

    private static void RegisterBranchCards(IServiceCollection services)
    {
        services.AddSingleton<IBranchCardSource, BranchCardReader>();
        services.AddSingleton<IBranchBusinesses, BranchBusinesses>(); // ST-080: grievance conflicts
        services.AddSingleton<ICatalogBranchAccess, CatalogBranchAccess>(); // ST-060: offer writes
    }

    /// <summary>
    /// The worker's claim jobs (ST-050): the hourly expiry of unanswered information requests, the daily evidence
    /// retention (OD-11), and a deleted account's claims and drafts (EVT-04); the daily end of a shop's earlier phone
    /// numbers (BUG-065); and the storefront points Media's scan measures a photo against (ST-052 slice 4).
    /// </summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(ClaimReviewOptions.From(configuration))
            .AddSingleton<IJobHandler, ClaimExpiryJob>().AddSingleton(ClaimExpiryJob.Schedule)
            .AddSingleton<IJobHandler, ClaimEvidenceRetentionJob>().AddSingleton(ClaimEvidenceRetentionJob.Schedule)
            .AddSingleton<IDatabaseGaugeSource, ClaimEvidenceRetentionGauge>()
            .AddSingleton(BranchContactOptions.From(configuration))
            .AddSingleton<IJobHandler, ContactHistoryRetentionJob>().AddSingleton(ContactHistoryRetentionJob.Schedule)
            // BUG-100: the texts that no save has read for barred words, and all of them after the list changes.
            .AddSingleton<IJobHandler>(provider => new WordCheckJob(ProviderTexts.JobType, ProviderTexts.All,
                provider.GetRequiredService<JobScheduler>()))
            .AddSingleton(new RecurringJob(ProviderTexts.JobType, WordCheckJob.Interval))
            .AddEventConsumer<ClaimantDeletion>()
            .AddEventConsumer<OwnerlessBusinesses>()
            .AddSingleton<IClaimEvidenceHolds, ClaimEvidenceHolds>()
            .AddSingleton<IStorefrontPoints, StorefrontPoints>()
            // ST-060 slice 2: Catalog's purge reads which branches were archived, and since when (S-7).
            .AddSingleton<IArchivedBranchSource, ArchivedBranchSource>();

    /// <summary>
    /// ST-083: the <c>starter-listings</c> command, for the worker alone and only when it runs it. It needs Taxonomy's
    /// services beside it.
    /// </summary>
    public static void RegisterStarterListings(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(StarterRemovalKeys.From(configuration)).AddSingleton<StarterTaxonomy>()
            .AddSingleton<StarterListingWriter>().AddSingleton<StarterListingCommands>();

    /// <summary>
    /// ST-115: the claims and the businesses of a person's file (<see cref="IPersonalDataPart"/>), for the worker's
    /// job, and which businesses are theirs, which Catalog's part asks too.
    /// </summary>
    public static void RegisterPersonalData(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(ClaimReviewOptions.From(configuration));
        services.AddFieldEncryptor(configuration).AddSingleton<PrivateAddresses>()
            .AddSingleton<IPersonalBusinesses, PersonalBusinesses>()
            .AddSingleton<IPersonalDataPart, ClaimsDataPart>().AddSingleton<IPersonalDataPart, BusinessesDataPart>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        ProfileEndpoints.Map(app);
        ProviderEndpoints.Map(app);
        BranchEndpoints.Map(app);
        BranchScheduleEndpoints.Map(app);
        AdminVerificationEndpoints.Map(app);
        AdminBranchReviewEndpoints.Map(app);
        AdminBusinessRenameEndpoints.Map(app);
        AdminBusinessWebsiteEndpoints.Map(app);
        AdminEnforcementEndpoints.Map(app);
        SitemapBranchEndpoints.Map(app);
    }
}
