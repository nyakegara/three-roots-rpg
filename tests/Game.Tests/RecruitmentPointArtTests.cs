using Game.MonoGame.Rendering;
using Xunit;

namespace Game.Tests;

public sealed class RecruitmentPointArtTests
{
    [Theory]
    [InlineData("starting-clearing", "poi.flora.root-greenhouse")]
    [InlineData("flora-tier-two", "poi.flora.sunny-clearing")]
    [InlineData("flora-tier-three", "poi.flora.spore-circle")]
    public void CampaignSiteIds_ResolveTheirActualBuildings(string siteId, string expected) =>
        Assert.Equal(expected, RecruitmentPointArt.GetAssetKey(siteId));

    [Theory]
    [InlineData("root-greenhouse", "poi.flora.root-greenhouse")]
    [InlineData("sunny-clearing", "poi.flora.sunny-clearing")]
    [InlineData("spore-circle", "poi.flora.spore-circle")]
    [InlineData("order-barracks", "poi.human.order-barracks")]
    [InlineData("human-order-recruitment", "poi.human.order-barracks")]
    [InlineData("undead-nachzehrer-recruitment", "poi.undead.burial-yard")]
    [InlineData("undead-vetala-recruitment", "poi.undead.burial-yard")]
    public void GetAssetKey_ReturnsArtForKnownRecruitmentSites(string siteId, string expectedKey)
    {
        Assert.Equal(expectedKey, RecruitmentPointArt.GetAssetKey(siteId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown-site")]
    public void GetAssetKey_ReturnsNullForUnknownRecruitmentSites(string? siteId)
    {
        Assert.Null(RecruitmentPointArt.GetAssetKey(siteId));
    }
}
