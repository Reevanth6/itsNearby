using System.Text.Json;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Catalog.Contracts;

namespace ItsNearby.ArchitectureTests;

/// <summary>
/// ST-060 slice 4: the guest offer answers are allowlists (ARC-02.5; design §12). Each type's fields are listed, so
/// a field added to one fails here until it is reviewed; none names a place, an actor, a SKU or a quantity (LOC-05,
/// S-8). That the readers fill them is in <c>PublicOfferApiTests</c> and <c>PublicOfferPreviewTests</c>.
/// </summary>
public sealed class OfferContractTests
{
    private static readonly string[] ForbiddenWords =
    [
        "Lat", "Lon", "Point", "Address", "Distance", "Pincode", "Coverage", "Sku", "Quantity", "CreatedBy",
        "UpdatedBy", "Actor", "Phone", "Email", "Evidence", "Private"
    ];

    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData(typeof(OfferCard), "Id,Title,CategoryId,Brand,Model,Price,Stock,ValidUntil,Images,Slug,"
        + "Availability,Stay")]
    [InlineData(typeof(OfferCardPrice), "Type,Amount,MaxAmount,Unit,MinHours,Currency,ConfirmedAt,Freshness")]
    [InlineData(typeof(OfferCardStock), "Status,ConfirmedAt,Freshness")]
    [InlineData(typeof(OfferDetailDto), "Id,Title,CategoryId,Brand,Model,Price,Stock,ValidUntil,Images,Description,"
        + "DescriptionKn,Attributes,Batches,ServiceDetails,Branch,Slug,Availability,Stay")]
    [InlineData(typeof(StayDto), "For,Included")]
    [InlineData(typeof(RentalAvailabilityDto), "State,AvailableFrom,ConfirmedAt,CurrentUntil")]
    [InlineData(typeof(OfferDetailPrice), "Type,Amount,MaxAmount,Unit,MinHours,Mrp,Currency,ConfirmedAt,Freshness")]
    [InlineData(typeof(OfferServiceDetails), "ConfirmedAt,Freshness")]
    [InlineData(typeof(OfferBranchSummary), "Id,Name,Slug,LocationType,LocalityName,IsVerifiedProvider")]
    [InlineData(typeof(OfferBatchDto), "Days,StartTime,EndTime,AgeGroup,Level,Note")]
    public void A_public_offer_type_has_exactly_its_listed_fields(Type answerType, string fields)
    {
        // ARC-02.5: a new public field is a decision, so it is added here on purpose.
        Assert.Equal(fields.Split(','), answerType.GetProperties().Select(property => property.Name));
    }

    [Theory]
    [InlineData(typeof(OfferCard))]
    [InlineData(typeof(OfferCardPrice))]
    [InlineData(typeof(OfferCardStock))]
    [InlineData(typeof(OfferDetailDto))]
    [InlineData(typeof(OfferDetailPrice))]
    [InlineData(typeof(OfferServiceDetails))]
    [InlineData(typeof(RentalAvailabilityDto))]
    [InlineData(typeof(StayDto))]
    [InlineData(typeof(OfferBranchSummary))]
    [InlineData(typeof(OfferBatchDto))]
    public void No_public_offer_field_names_a_place_an_actor_or_a_providers_own_detail(Type answerType)
    {
        // LOC-05.1, S-8, design §12: no coordinates, address, distance, SKU, quantity or actor in any answer.
        Assert.DoesNotContain(answerType.GetProperties(), property =>
            ForbiddenWords.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void A_card_leaves_out_what_it_doesnt_have()
    {
        // AC-CAT-02, V2-LIF-03.1: a QUOTE has no amount, range, unit or minimum hours, and a card without stock no
        // stock, in the JSON itself; the confirmation time stays, null when there is none (S-9).
        var card = new OfferCard(Guid.NewGuid(), "Usha fan", Guid.NewGuid(), null, null,
            new OfferCardPrice("QUOTE", null, null, null, null, "INR", null, "STALE"), null, null, []);

        var json = JsonSerializer.SerializeToElement(card, ApiJson);

        Assert.Equal(["id", "title", "categoryId", "price", "images"],
            json.EnumerateObject().Select(field => field.Name));
        Assert.Equal(["type", "currency", "confirmedAt", "freshness"],
            json.GetProperty("price").EnumerateObject().Select(field => field.Name));
    }
}
