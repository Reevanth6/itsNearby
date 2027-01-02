namespace ItsNearby.Modules.Provider;

/// <summary>
/// What a kind of place on the map is for us: the category's slug, whether such a place may be somebody's home, and
/// whether it is a plain directory entry, which nobody can claim (banks and ATMs, DEC-078).
/// </summary>
public sealed record StarterKind(string CategorySlug, bool MayBeAHome = false, bool IsDirectoryEntry = false);

/// <summary>
/// The kinds of place that may become a starter listing (ST-083 design §3, §9.4), as <c>key=value</c> on the map. Only
/// kinds that mean one category of ours: a kind that isn't here, or that means two (clothes, hardware), stays out. A
/// change here takes a new <see cref="StarterPlaceRules.Version"/>. <c>StarterKindsCatalogTests</c> holds each slug,
/// and who may work from home, against the catalog.
/// </summary>
public static class StarterKinds
{
    /// <summary>The map's keys that say what a place is, the most telling first: a shop in a park is a shop.</summary>
    private static readonly string[] Keys = ["shop", "craft", "amenity", "office", "leisure", "tourism"];

    private static readonly Dictionary<string, StarterKind> Kinds = new(StringComparer.Ordinal)
    {
        // Food and daily needs
        ["amenity=restaurant"] = new("restaurants"), ["amenity=fast_food"] = new("restaurants"),
        ["amenity=cafe"] = new("cafes"), ["amenity=ice_cream"] = new("ice-cream"),
        ["shop=supermarket"] = new("supermarket"), ["shop=convenience"] = new("kirana-general-store"),
        ["shop=general"] = new("kirana-general-store"), ["shop=kiosk"] = new("kirana-general-store"),
        ["shop=bakery"] = new("bakery"), ["shop=confectionery"] = new("sweets-snacks"),
        ["shop=greengrocer"] = new("fruits-vegetables"), ["shop=dairy"] = new("milk-dairy"),
        ["shop=butcher"] = new("meat-chicken-fish"), ["shop=seafood"] = new("meat-chicken-fish"),
        ["amenity=pharmacy"] = new("pharmacy"), ["shop=chemist"] = new("pharmacy"),
        // Care, clothes and things to buy
        ["shop=hairdresser"] = new("salon-barber"), ["leisure=fitness_centre"] = new("gym"),
        ["shop=jewelry"] = new("gold-diamond-jewellery"), ["shop=watches"] = new("watches"),
        ["shop=shoes"] = new("footwear"), ["shop=bag"] = new("bags-luggage"),
        ["shop=fabric"] = new("fabrics-dress-materials"), ["shop=optician"] = new("eye-clinics-opticians"),
        ["shop=electronics"] = new("tvs-home-appliances"), ["shop=appliance"] = new("tvs-home-appliances"),
        ["shop=computer"] = new("laptops-computers"), ["shop=mobile_phone"] = new("mobile-phones-accessories"),
        ["shop=furniture"] = new("furniture"), ["shop=bed"] = new("mattresses"),
        ["shop=houseware"] = new("kitchenware-utensils"), ["shop=curtain"] = new("curtains-upholstery"),
        ["shop=carpet"] = new("carpets-rugs"),
        ["shop=electrical"] = new("switches-sockets-wiring"), ["shop=lighting"] = new("lights-led"),
        ["shop=paint"] = new("paints-painting-supplies"), ["shop=tiles"] = new("tiles-granite"),
        ["shop=sports"] = new("sports-goods-shops"), ["shop=toys"] = new("toy-stores"),
        ["shop=books"] = new("bookstores"), ["shop=stationery"] = new("stationery"),
        ["shop=copyshop"] = new("xerox-printing"), ["shop=gift"] = new("gift-shops"),
        ["shop=florist"] = new("flowers-garlands"), ["shop=garden_centre"] = new("plant-nurseries"),
        ["shop=musical_instrument"] = new("musical-instrument-shops"),
        ["shop=pet"] = new("pet-shops-food"), ["amenity=veterinary"] = new("veterinary-clinics"),
        // Vehicles, travel and offices
        ["shop=car_repair"] = new("car-service-repair"), ["shop=motorcycle_repair"] = new("bike-service-mechanic"),
        ["shop=tyres"] = new("tyres-puncture-repair"), ["shop=car_parts"] = new("spare-parts-accessories"),
        ["shop=bicycle"] = new("cycling-shops-repair"),
        ["shop=travel_agency"] = new("travel-agents-tour-operators"),
        ["amenity=events_venue"] = new("function-party-halls"),
        ["amenity=coworking_space"] = new("co-working-spaces"), ["office=coworking"] = new("co-working-spaces"),
        ["office=courier"] = new("courier-parcel-services"),
        // Trades that are often run from home (§3): out until a walk of their own finds no home among them
        ["shop=tailor"] = new("tailoring-stitching", MayBeAHome: true),
        ["craft=tailor"] = new("tailoring-stitching", MayBeAHome: true),
        ["shop=beauty"] = new("beauty-parlour", MayBeAHome: true),
        ["shop=pastry"] = new("bakery", MayBeAHome: true),
        ["shop=boutique"] = new("womenswear", MayBeAHome: true),
        ["shop=photo"] = new("photographers-videographers", MayBeAHome: true),
        ["craft=photographer"] = new("photographers-videographers", MayBeAHome: true),
        ["shop=interior_decoration"] = new("home-decor", MayBeAHome: true),
        ["amenity=kindergarten"] = new("pre-school-play-school", MayBeAHome: true),
        ["amenity=childcare"] = new("day-care-creche", MayBeAHome: true),
        // Trades that go to the customer, or may (the catalog's typical place isn't a shop)
        ["craft=carpenter"] = new("carpentry", MayBeAHome: true),
        ["craft=electrician"] = new("electrician", MayBeAHome: true),
        ["craft=plumber"] = new("plumbing", MayBeAHome: true),
        ["shop=kitchen"] = new("modular-kitchen-interiors", MayBeAHome: true),
        ["amenity=driving_school"] = new("driving-school", MayBeAHome: true),
        ["amenity=car_wash"] = new("car-wash-detailing", MayBeAHome: true),
        // Places to stay: a women's PG never shows where it is (DEC-091)
        ["tourism=guest_house"] = new("service-apartments-guest-houses", MayBeAHome: true),
        ["tourism=hostel"] = new("pg-hostels", MayBeAHome: true),
        // Shown, never claimable (DEC-078)
        ["amenity=bank"] = new("banks-atms", IsDirectoryEntry: true),
        ["amenity=atm"] = new("banks-atms", IsDirectoryEntry: true)
    };

    /// <summary>
    /// 08 §3.26, and the kinds that DEC-078 and DEC-122 keep closed: a place that says one of these in any tag stays
    /// out, whatever else it is.
    /// </summary>
    private static readonly HashSet<string> BarredKinds = new(StringComparer.Ordinal)
    {
        "shop=alcohol", "shop=wine", "shop=tobacco", "shop=e-cigarette", "shop=weapons", "shop=pyrotechnics",
        "shop=fireworks", "shop=erotic", "shop=lottery", "shop=massage", "shop=pawnbroker", "shop=money_lender",
        "craft=brewery", "craft=distillery", "craft=winery",
        "amenity=bar", "amenity=pub", "amenity=biergarten", "amenity=nightclub", "amenity=stripclub",
        "amenity=gambling", "amenity=casino", "amenity=hookah_lounge", "leisure=adult_gaming_centre",
        "amenity=bureau_de_change", "amenity=money_transfer",
        "amenity=clinic", "amenity=hospital", "amenity=doctors", "amenity=dentist", "amenity=blood_bank",
        "office=lawyer", "office=notary", "office=accountant", "office=tax_advisor", "office=estate_agent",
        "office=financial", "office=insurance"
    };

    /// <summary>Tags that say a place is also a bar or makes its own beer, whatever their value but "no".</summary>
    private static readonly string[] BarredKeys = ["bar", "microbrewery", "brewery", "hookah"];

    /// <summary>
    /// The care that a shop of ours may give. All other care is closed (DEC-078), also under a word we never saw.
    /// </summary>
    private static readonly HashSet<string> OpenCare = new(StringComparer.Ordinal) { "pharmacy", "optometrist", "no" };

    public static IReadOnlyDictionary<string, StarterKind> All => Kinds;

    public static IEnumerable<string> Barred => BarredKinds.Concat(BarredKeys.Select(key => $"{key}=*"))
        .Concat(OpenCare.Select(care => $"healthcare<>{care}"));

    /// <summary>Every allowed kind the place's tags name, the most telling first.</summary>
    public static IEnumerable<StarterKind> Of(IReadOnlyDictionary<string, string> tags) =>
        Keys.SelectMany(key => ValuesOf(tags, key).Select(value => Kinds.GetValueOrDefault($"{key}={value}")))
            .OfType<StarterKind>();

    public static bool IsBarred(IReadOnlyDictionary<string, string> tags) =>
        tags.Keys.Any(key => ValuesOf(tags, key).Any(value => BarredKinds.Contains($"{key}={value}")))
        || BarredKeys.Any(key => ValuesOf(tags, key).Any(value => value != "no"))
        || ValuesOf(tags, "healthcare").Any(care => !OpenCare.Contains(care));

    /// <summary>A tag's values: the map joins several with a semicolon.</summary>
    internal static IEnumerable<string> ValuesOf(IReadOnlyDictionary<string, string> tags, string key) =>
        tags.TryGetValue(key, out var joined)
            ? joined.ToLowerInvariant().Split(';',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
}
