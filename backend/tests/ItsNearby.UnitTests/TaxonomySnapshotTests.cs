using ItsNearby.Modules.Taxonomy;

namespace ItsNearby.UnitTests;

/// <summary>
/// The in-memory taxonomy (DEC-010, ReqSec/08): visibility, the tree, clusters, search within categories, and
/// behaviour profiles and attributes inherited down the tree (08 §1.6).
/// </summary>
public sealed class TaxonomySnapshotTests
{
    private static readonly Guid HomeServices = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Plumbing = Guid.Parse("00000000-0000-0000-0000-000000000011");
    private static readonly Guid TapRepair = Guid.Parse("00000000-0000-0000-0000-000000000111");
    private static readonly Guid Electrician = Guid.Parse("00000000-0000-0000-0000-000000000012");
    private static readonly Guid Doctors = Guid.Parse("00000000-0000-0000-0000-000000000021");
    private static readonly Guid Dance = Guid.Parse("00000000-0000-0000-0000-000000000031");
    private static readonly Guid Unclustered = Guid.Parse("00000000-0000-0000-0000-000000000041");

    // Migration 0004's platform defaults (OD-07).
    private static readonly FreshnessRow[] DefaultFreshness =
    [
        new(null, "PRICE", TimeSpan.FromDays(30)), new(null, "STOCK", TimeSpan.FromHours(72)),
        new(null, "SERVICE_DETAILS", TimeSpan.FromDays(90)),
        new(null, "AVAILABILITY", TimeSpan.FromDays(5))
    ];

    private static readonly ProfileRow DefaultProfile = new()
    {
        TypicalLocationType = "STOREFRONT",
        AllowedLocationTypes = ["STOREFRONT", "SERVICE_AREA_ONLY", "HYBRID"],
        AllowedPriceTypes = ["FIXED", "STARTING_AT", "HOURLY", "QUOTE"],
        RequiredCredential = TaxonomySnapshot.NoCredential,
        IsStockTracked = false,
        IsRestricted = false,
        IsDirectoryOnly = false,
        AreReviewsEnabled = true,
        ReviewDimensions = [],
        ArePromotionsAllowed = true,
        AreBatchesAllowed = false,
        IsClosedToBusinesses = false
    };

    [Fact]
    public void Roots_and_children_are_listed_in_admin_order()
    {
        var taxonomy = Build();

        Assert.Equal([HomeServices, Doctors, Dance, Unclustered], Ids(taxonomy.ChildrenOf(null)));
        Assert.Equal([Plumbing, Electrician], Ids(taxonomy.ChildrenOf(HomeServices)));
        Assert.Equal([HomeServices], Ids(taxonomy.RootsOf("HOME_SERVICES")));
        Assert.True(taxonomy.HasChildren(HomeServices));
        Assert.False(taxonomy.HasChildren(Electrician));
    }

    [Fact]
    public void Inactive_categories_their_children_and_inactive_clusters_are_hidden()
    {
        var taxonomy = Build(
            categories: [.. Categories().Select(row => row.Id == Plumbing ? row with { IsActive = false } : row)],
            clusters: [.. Clusters().Select(row => row.Code == "CLASSES" ? row with { IsActive = false } : row)]);

        Assert.Null(taxonomy.Find(Plumbing));
        Assert.Null(taxonomy.Find(TapRepair)); // its parent is inactive
        Assert.Null(taxonomy.Find(Dance)); // its cluster is inactive
        Assert.NotNull(taxonomy.Find(Unclustered)); // no cluster is fine
    }

    [Fact]
    public void A_visible_category_is_found_by_its_slug_in_any_case_and_a_hidden_one_is_not()
    {
        // ST-042: the web's category pages; a hidden category has no page.
        var visibleTaxonomy = Build();
        var withPlumbingHidden = Build(
            categories: [.. Categories().Select(row => row.Id == Plumbing ? row with { IsActive = false } : row)]);
        var homeServicesSlug = visibleTaxonomy.Find(HomeServices)!.Row.Slug;
        var plumbingSlug = visibleTaxonomy.Find(Plumbing)!.Row.Slug;

        Assert.Equal(HomeServices, visibleTaxonomy.FindBySlug(homeServicesSlug.ToUpperInvariant())?.Id);
        Assert.Null(withPlumbingHidden.FindBySlug(plumbingSlug));
        Assert.Null(withPlumbingHidden.FindBySlug("no-such-category"));
    }

    [Fact]
    public void A_category_whose_parent_was_not_loaded_is_hidden()
    {
        // TaxonomyStore leaves out a category with no English name; its children must not float to the top.
        var taxonomy = Build(categories: [.. Categories().Where(row => row.Id != Plumbing)]);

        Assert.Null(taxonomy.Find(TapRepair));
    }

    [Fact]
    public void Only_clusters_with_visible_categories_are_listed_in_admin_order()
    {
        var taxonomy = Build(clusters: [.. Clusters(), new ClusterRow("PETS", "Pets", null, 4, true, false)]);

        Assert.Equal(["HOME_SERVICES", "HEALTH", "CLASSES"],
            taxonomy.ClustersInUse().Select(cluster => cluster.Code));
        Assert.Equal("ಆರೋಗ್ಯ", taxonomy.Cluster("HEALTH")!.NameKn);
        Assert.Null(taxonomy.Cluster(null));
    }

    [Fact]
    public void Home_shortcuts_follow_their_rank_and_skip_clusters_without_categories()
    {
        // DEC-011: rank order, not admin order; a ranked cluster with no visible category is no shortcut.
        var taxonomy = Build(clusters:
        [
            new("HOME_SERVICES", "Home services", null, 1, true, false, HomeShortcutRank: 3),
            new("HEALTH", "Health & medical", null, 2, true, true),
            new("CLASSES", "Classes & learning", null, 3, true, false, HomeShortcutRank: 1),
            new("PETS", "Pets", null, 4, true, false, HomeShortcutRank: 2)
        ]);

        Assert.Equal(["CLASSES", "HOME_SERVICES"], taxonomy.HomeShortcuts().Select(cluster => cluster.Code));
    }

    [Fact]
    public void Home_shortcuts_with_the_same_rank_fall_back_to_code_order()
    {
        // The unique index rules this out in the database; a snapshot built by hand still sorts the same way.
        var taxonomy = Build(clusters:
        [
            new("HOME_SERVICES", "Home services", null, 1, true, false, HomeShortcutRank: 1),
            new("HEALTH", "Health & medical", null, 2, true, true),
            new("CLASSES", "Classes & learning", null, 3, true, false, HomeShortcutRank: 1)
        ]);

        Assert.Equal(["CLASSES", "HOME_SERVICES"], taxonomy.HomeShortcuts().Select(cluster => cluster.Code));
    }

    [Fact]
    public void Search_ranks_exact_then_word_prefix_then_contains_then_misspellings()
    {
        var taxonomy = Build(aliases:
            [new AliasRow(TapRepair, "nalli repair", "kn-Latn"), new AliasRow(Plumbing, "pipe fitting", "en")]);

        Assert.Equal([TapRepair], Ids(taxonomy.Search("nalli", null, 20))); // alias, transliterated (08 §1.4)
        Assert.Equal([Plumbing], Ids(taxonomy.Search("ಕೊಳಾಯಿ", null, 20))); // Kannada name
        Assert.Equal([Dance], Ids(taxonomy.Search("barathnatyam", null, 20))); // misspelling
        Assert.Equal([Plumbing, TapRepair], Ids(taxonomy.Search("plumbing", null, 20))); // exact, then contains
        Assert.Empty(taxonomy.Search("zzz", null, 20));
    }

    [Fact]
    public void Search_can_be_narrowed_to_a_cluster_and_is_capped()
    {
        var taxonomy = Build();

        Assert.Equal([Plumbing], Ids(taxonomy.Search("plumbing", "HOME_SERVICES", 1)));
        Assert.Empty(taxonomy.Search("plumbing", "HEALTH", 20));
    }

    [Fact]
    public void Equal_matches_keep_admin_order()
    {
        var taxonomy = Build(aliases:
            [new AliasRow(Electrician, "home fix", "en"), new AliasRow(Plumbing, "home fix", "en")]);

        Assert.Equal([Plumbing, Electrician], Ids(taxonomy.Search("home fix", "HOME_SERVICES", 20)));
    }

    [Fact]
    public void Ancestors_are_listed_root_first()
    {
        var taxonomy = Build();

        Assert.Equal([HomeServices, Plumbing], Ids(taxonomy.AncestorsOf(taxonomy.Find(TapRepair)!)));
        Assert.Empty(taxonomy.AncestorsOf(taxonomy.Find(HomeServices)!));
    }

    [Fact]
    public void A_category_with_no_profile_gets_the_platform_default()
    {
        var taxonomy = Build();

        var profile = taxonomy.ProfileOf(taxonomy.Find(Unclustered)!);

        Assert.Equal("STOREFRONT", profile.TypicalLocationType);
        Assert.Equal(["FIXED", "STARTING_AT", "HOURLY", "QUOTE"], profile.AllowedPriceTypes);
        Assert.Null(profile.RequiredCredential); // NONE is shown as no credential
        Assert.False(profile.IsRestricted);
        Assert.True(profile.AreReviewsEnabled);
        Assert.True(profile.ArePromotionsAllowed);
        Assert.False(profile.AreBatchesAllowed);
    }

    [Fact]
    public void Each_field_comes_from_the_nearest_category_that_sets_it()
    {
        // 08 §1.6: Home services sets the location type and review dimensions; Plumbing narrows the price types.
        var taxonomy = Build(profiles:
        [
            DefaultProfile,
            Profile(HomeServices) with
            {
                TypicalLocationType = "SERVICE_AREA_ONLY", ReviewDimensions = ["punctuality", "price_fairness"]
            },
            Profile(Plumbing) with
            {
                AllowedPriceTypes = ["STARTING_AT", "QUOTE"], AreBatchesAllowed = true, IsClosedToBusinesses = true
            },
            Profile(TapRepair) with { TypicalLocationType = "HYBRID", IsStockTracked = true }
        ]);

        var tapRepair = taxonomy.ProfileOf(taxonomy.Find(TapRepair)!);
        var plumbing = taxonomy.ProfileOf(taxonomy.Find(Plumbing)!);

        Assert.Equal("HYBRID", tapRepair.TypicalLocationType); // its own
        Assert.True(tapRepair.IsStockTracked);
        Assert.Equal(["STARTING_AT", "QUOTE"], tapRepair.AllowedPriceTypes); // from Plumbing
        Assert.Equal(["punctuality", "price_fairness"], tapRepair.ReviewDimensions); // from Home services
        Assert.Equal("SERVICE_AREA_ONLY", plumbing.TypicalLocationType);
        Assert.False(plumbing.IsStockTracked); // the default
        Assert.True(tapRepair.AreBatchesAllowed); // ST-060, 08 G-3: from Plumbing
        Assert.True(tapRepair.IsClosedToBusinesses); // ST-064: from Plumbing
    }

    [Fact]
    public void Restricted_comes_from_the_cluster_unless_a_profile_says_otherwise()
    {
        // 08 §5: Health & medical is restricted; a category in it can be marked otherwise by an admin.
        var taxonomy = Build(profiles:
        [
            DefaultProfile,
            Profile(Doctors) with { RequiredCredential = "MEDICAL_REGISTRATION" }
        ]);
        var opened = Build(profiles: [DefaultProfile, Profile(Doctors) with { IsRestricted = false }]);

        var doctors = taxonomy.ProfileOf(taxonomy.Find(Doctors)!);

        Assert.True(doctors.IsRestricted);
        Assert.Equal("MEDICAL_REGISTRATION", doctors.RequiredCredential);
        Assert.False(opened.ProfileOf(opened.Find(Doctors)!).IsRestricted);
        Assert.False(taxonomy.ProfileOf(taxonomy.Find(Plumbing)!).IsRestricted); // cluster not restricted
    }

    [Fact]
    public void Attributes_are_inherited_and_a_child_replaces_a_parent_definition_by_key()
    {
        var taxonomy = Build(attributes:
        [
            Attribute(HomeServices, "visit_charge", "Visit charge"),
            Attribute(HomeServices, "emergency", "Emergency visits"),
            Attribute(Plumbing, "emergency", "24-hour plumbing"),
            Attribute(TapRepair, "brand", "Tap brand")
        ]);

        var attributes = taxonomy.AttributesOf(taxonomy.Find(TapRepair)!);

        Assert.Equal(["emergency", "visit_charge", "brand"], attributes.Select(attribute => attribute.Key));
        Assert.Equal("24-hour plumbing", attributes[0].LabelEn);
        Assert.Empty(taxonomy.AttributesOf(taxonomy.Find(Unclustered)!));
    }

    [Fact]
    public void Kannada_names_match_with_or_without_a_zero_width_non_joiner()
    {
        // Keyboards differ: "ಫ್ಯಾನ್‌ಗಳು" (with U+200C) and "ಫ್ಯಾನ್ಗಳು" must be the same word (08 §1.4, NFR-11).
        var taxonomy = Build(categories:
        [
            .. Categories(),
            Category(Guid.Parse("00000000-0000-0000-0000-000000000051"), null, "fans", null, 5, "Fans",
                "ಫ್ಯಾನ್\u200Cಗಳು")
        ]);

        var found = Assert.Single(taxonomy.Search("ಫ್ಯಾನ್ಗಳು", null, 20));

        Assert.Equal("fans", found.Row.Slug);
    }

    [Fact]
    public void A_parent_loop_fails_the_load_instead_of_overflowing_the_stack()
    {
        var looped = Categories().Select(row => row.Id == HomeServices ? row with { ParentId = TapRepair } : row);

        var error = Assert.Throws<InvalidOperationException>(() => Build(categories: [.. looped]));

        Assert.Contains("parent loop", error.Message);
    }

    [Fact]
    public void A_tree_four_levels_deep_loads_and_its_deepest_category_is_found()
    {
        // 08 §1.3: depth 0–4, so five levels are allowed: a root and four below it.
        var taxonomy = Build(categories: Chain(levels: 5));

        var deepest = taxonomy.Find(LevelId(5));

        Assert.NotNull(deepest);
        Assert.Equal(4, taxonomy.AncestorsOf(deepest).Count);
    }

    [Fact]
    public void A_tree_deeper_than_four_levels_fails_the_load()
    {
        // Six levels: a root and five below it.
        var error = Assert.Throws<InvalidOperationException>(() => Build(categories: Chain(levels: 6)));

        Assert.Contains("levels deep", error.Message);
    }

    [Theory]
    [InlineData(nameof(ProfileRow.TypicalLocationType))]
    [InlineData(nameof(ProfileRow.AllowedLocationTypes))]
    [InlineData(nameof(ProfileRow.AllowedPriceTypes))]
    [InlineData(nameof(ProfileRow.RequiredCredential))]
    [InlineData(nameof(ProfileRow.IsStockTracked))]
    [InlineData(nameof(ProfileRow.IsRestricted))]
    [InlineData(nameof(ProfileRow.IsDirectoryOnly))]
    [InlineData(nameof(ProfileRow.AreReviewsEnabled))]
    [InlineData(nameof(ProfileRow.ReviewDimensions))]
    [InlineData(nameof(ProfileRow.ArePromotionsAllowed))]
    [InlineData(nameof(ProfileRow.AreBatchesAllowed))]
    [InlineData(nameof(ProfileRow.IsClosedToBusinesses))]
    public void A_default_profile_missing_a_field_fails_the_load(string field)
    {
        // ck_category_profiles_default_complete guards this; the load checks it too, once, instead of each request.
        var incomplete = field switch
        {
            nameof(ProfileRow.TypicalLocationType) => DefaultProfile with { TypicalLocationType = null },
            nameof(ProfileRow.AllowedLocationTypes) => DefaultProfile with { AllowedLocationTypes = null },
            nameof(ProfileRow.AllowedPriceTypes) => DefaultProfile with { AllowedPriceTypes = null },
            nameof(ProfileRow.RequiredCredential) => DefaultProfile with { RequiredCredential = null },
            nameof(ProfileRow.IsStockTracked) => DefaultProfile with { IsStockTracked = null },
            nameof(ProfileRow.IsRestricted) => DefaultProfile with { IsRestricted = null },
            nameof(ProfileRow.IsDirectoryOnly) => DefaultProfile with { IsDirectoryOnly = null },
            nameof(ProfileRow.AreReviewsEnabled) => DefaultProfile with { AreReviewsEnabled = null },
            nameof(ProfileRow.ReviewDimensions) => DefaultProfile with { ReviewDimensions = null },
            nameof(ProfileRow.ArePromotionsAllowed) => DefaultProfile with { ArePromotionsAllowed = null },
            nameof(ProfileRow.AreBatchesAllowed) => DefaultProfile with { AreBatchesAllowed = null },
            _ => DefaultProfile with { IsClosedToBusinesses = null }
        };

        var error = Assert.Throws<InvalidOperationException>(() => Build(profiles: [incomplete]));

        Assert.Contains(field, error.Message);
    }

    [Fact]
    public void The_search_vocabulary_has_the_visible_categories_every_locality_and_the_synonyms() // ST-031
    {
        LocalityRow[] localities =
        [
            new()
            {
                Id = Guid.Parse("00000000-0000-0000-0000-0000000007a1"), NameEn = "Whitefield", NameKn = "ವೈಟ್ಫೀಲ್ಡ್",
                Slug = "whitefield",
                Aliases = ["vaitfild"], Lat = 12.97, Lon = 77.75, Kind = "SUBURB", IsPriorityNeighborhood = true
            },
            new()
            {
                Id = Guid.Parse("00000000-0000-0000-0000-0000000007a2"), NameEn = "Kannalli", Slug = "kannalli",
                Kind = "VILLAGE"
            }
        ];
        SynonymRow[] synonyms =
            [new() { Locale = "en", TermNormalized = "tooth brush", ExpandsTo = ["toothbrush"], Kind = "COMPOUND" }];
        var snapshot = TaxonomySnapshot.Build(new TaxonomyRows(
            [.. Categories().Select(row => row.Id == Electrician ? row with { IsActive = false } : row)],
            [new AliasRow(TapRepair, "nalli repair", "kn-Latn")], Clusters(), [DefaultProfile], [], localities,
            synonyms, DefaultFreshness), misspellingThreshold: 0.3);

        var vocabulary = snapshot.SearchVocabulary;

        var categoryIds = vocabulary.Categories.Select(category => category.Id).ToList();
        Assert.Equal([HomeServices, Plumbing, Doctors, Dance, Unclustered, TapRepair], categoryIds); // id order
        var tapRepair = vocabulary.Categories[^1];
        Assert.Equal(("SERVICE", "Tap repair (plumbing)", (string?)null),
            (tapRepair.Kind, tapRepair.NameEn, tapRepair.NameKn));
        Assert.Equal([new("kn-Latn", "nalli repair")], tapRepair.Aliases);
        Assert.Equal(Plumbing, tapRepair.ParentId); // ST-032: categories below a chosen one
        Assert.Null(vocabulary.Categories[0].ParentId);
        Assert.Equal(new(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90)), tapRepair.Freshness);
        Assert.Equal(tapRepair.Freshness, vocabulary.DefaultFreshness);
        Assert.Equal(["Whitefield", "Kannalli"], vocabulary.Localities.Select(locality => locality.NameEn));
        var whitefield = vocabulary.Localities[0];
        Assert.Equal(("ವೈಟ್ಫೀಲ್ಡ್", 12.97, 77.75, true, 0, "vaitfild"),
            (whitefield.NameKn, whitefield.Lat, whitefield.Lon, whitefield.IsPriorityNeighborhood,
                whitefield.BreadthRank, Assert.Single(whitefield.Aliases)));
        Assert.Equal(5, vocabulary.Localities[1].BreadthRank); // a village, narrower than a suburb (DEC-014)
        var synonym = Assert.Single(vocabulary.Synonyms);
        Assert.Equal(("en", "tooth brush", "toothbrush", "COMPOUND"),
            (synonym.Locale, synonym.Term, Assert.Single(synonym.ExpandsTo), synonym.Kind));
    }

    [Fact]
    public void A_category_takes_each_freshness_window_from_the_nearest_category_that_sets_it() // 01 §5.4, ST-032
    {
        // Home services sets the price window and Plumbing the stock window; Tap repair sets none of its own.
        var taxonomy = Build(freshness:
        [
            .. DefaultFreshness, new(HomeServices, "PRICE", TimeSpan.FromDays(60)),
            new(HomeServices, "STOCK", TimeSpan.FromDays(9)), new(Plumbing, "STOCK", TimeSpan.FromDays(2))
        ]);

        var tapRepair = taxonomy.FreshnessOf(taxonomy.Find(TapRepair)!);
        var doctors = taxonomy.FreshnessOf(taxonomy.Find(Doctors)!);

        Assert.Equal(new(TimeSpan.FromDays(60), TimeSpan.FromDays(2), TimeSpan.FromDays(90)), tapRepair);
        Assert.Equal(new(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90)), doctors);
    }

    [Theory]
    [InlineData("PRICE")]
    [InlineData("STOCK")]
    [InlineData("SERVICE_DETAILS")]
    [InlineData("AVAILABILITY")]
    public void A_taxonomy_without_a_default_freshness_window_is_refused(string field) // ST-032
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            Build(freshness: [.. DefaultFreshness.Where(policy => policy.Field != field)]));

        Assert.Contains($"default {field} freshness window", error.Message);
    }

    [Fact]
    public void A_taxonomy_without_a_default_profile_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Build(profiles: []));

        Assert.Contains("default behaviour profile", error.Message);
    }

    private static TaxonomySnapshot Build(IReadOnlyList<CategoryRow>? categories = null,
        IReadOnlyList<AliasRow>? aliases = null, IReadOnlyList<ClusterRow>? clusters = null,
        IReadOnlyList<ProfileRow>? profiles = null, IReadOnlyList<AttributeRow>? attributes = null,
        IReadOnlyList<FreshnessRow>? freshness = null) =>
        TaxonomySnapshot.Build(new TaxonomyRows(categories ?? Categories(), aliases ?? [], clusters ?? Clusters(),
            profiles ?? [DefaultProfile], attributes ?? [], [], [], freshness ?? DefaultFreshness),
            misspellingThreshold: 0.3);

    private static List<CategoryRow> Categories() =>
    [
        Category(HomeServices, null, "home-services", "HOME_SERVICES", 1, "Home services", "ಗೃಹ ಸೇವೆಗಳು"),
        Category(Electrician, HomeServices, "electrician", "HOME_SERVICES", 2, "Electrician", null),
        Category(Plumbing, HomeServices, "plumbing", "HOME_SERVICES", 1, "Plumbing", "ಕೊಳಾಯಿ"),
        Category(TapRepair, Plumbing, "tap-repair", "HOME_SERVICES", 1, "Tap repair (plumbing)", null),
        Category(Doctors, null, "doctors", "HEALTH", 2, "Doctors", null),
        Category(Dance, null, "bharatanatyam", "CLASSES", 3, "Bharatanatyam", null),
        Category(Unclustered, null, "other", null, 4, "Other", null)
    ];

    private static List<ClusterRow> Clusters() =>
    [
        new("HOME_SERVICES", "Home services", "ಗೃಹ ಸೇವೆಗಳು", 1, true, false),
        new("HEALTH", "Health & medical", "ಆರೋಗ್ಯ", 2, true, true),
        new("CLASSES", "Classes & learning", null, 3, true, false)
    ];

    private static CategoryRow Category(Guid id, Guid? parentId, string slug, string? cluster, int sortOrder,
        string nameEn, string? nameKn) =>
        new(id, parentId, slug, "SERVICE", cluster, sortOrder, null, true, nameEn, nameKn, null, null);

    /// <summary>A chain of categories outside any cluster, each the parent of the next; level 1 is the root.</summary>
    private static List<CategoryRow> Chain(int levels) =>
    [
        .. Enumerable.Range(1, levels).Select(level => Category(LevelId(level),
            level == 1 ? null : LevelId(level - 1), $"level-{level}", null, 1, $"Level {level}", null))
    ];

    private static Guid LevelId(int level) => Guid.Parse($"00000000-0000-0000-0000-0000000006{level:00}");

    private static ProfileRow Profile(Guid categoryId) => new() { CategoryId = categoryId };

    private static AttributeRow Attribute(Guid categoryId, string key, string label) =>
        new() { CategoryId = categoryId, Key = key, DataType = "BOOLEAN", LabelEn = label };

    private static IEnumerable<Guid> Ids(IEnumerable<CategoryEntry> entries) => entries.Select(entry => entry.Id);
}
