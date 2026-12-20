using Game.Core.Combat;
using Game.Core.Combat.Generation;
using Game.Core.Geometry;
using Game.MonoGame;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;
using Xunit;

namespace Game.Tests;

public sealed class BattleCellClickResolutionTests
{
    [Fact]
    public void ReachableEmptyGroundCellWinsOverOversizedSpriteHit()
    {
        var largeSpriteCell = new HexCoord(1, 0);
        var reachableEmptyCell = new HexCoord(2, 1);

        var selected = BattleCellClickResolution.Resolve(largeSpriteCell, reachableEmptyCell,
            new HashSet<HexCoord> { reachableEmptyCell }, groundOccupied: false);

        Assert.Equal(reachableEmptyCell, selected);
    }

    [Fact]
    public void OccupiedOrUnreachableGroundKeepsSpritePicking()
    {
        var spriteCell = new HexCoord(1, 0);
        var groundCell = new HexCoord(2, 1);
        var reachable = new HashSet<HexCoord> { groundCell };

        Assert.Equal(spriteCell, BattleCellClickResolution.Resolve(spriteCell, groundCell, reachable,
            groundOccupied: true));
        Assert.Equal(spriteCell, BattleCellClickResolution.Resolve(spriteCell, groundCell,
            new HashSet<HexCoord>(),
            groundOccupied: false));
    }

    [Fact]
    public void EnlargedUndeadArtAndActionPoseFitInsideTheBattleViewport()
    {
        var field = new BattlefieldGenerator().Generate(50314);
        var layout = new HexLayout();
        foreach (var tile in field.Map.Tiles.Where(tile => tile.Coordinate.R is 0 or 7))
        foreach (var (unitId, expectedHeight) in new[]
                 {
                     ("undead.asura-preta", 168),
                     ("undead.nachzehrer", 120)
                 })
        {
            var center = layout.Center(tile);
            var bounds = BattleUnitSpriteLayout.Bounds(unitId,
                new Point((int)center.X, (int)center.Y));

            Assert.Equal(expectedHeight, bounds.Height);
            Assert.True(bounds.Left >= 0 && bounds.Right <= 1280,
                $"{unitId} is clipped horizontally on row {tile.Coordinate.R}: {bounds}.");
            Assert.True(bounds.Top >= 0, $"{unitId} is clipped at the top on row {tile.Coordinate.R}: {bounds}.");
            Assert.True(bounds.Bottom <= 610,
                $"{unitId} overlaps the battle HUD on row {tile.Coordinate.R}: {bounds}.");
            Assert.True(BattleUnitSpriteLayout.CountBounds("1", new Point((int)center.X, (int)center.Y)).Bottom <= 610,
                $"{unitId}'s stack badge overlaps the battle HUD on row {tile.Coordinate.R}.");
        }

        var topTile = field.Map.Tiles.First(tile => tile.Coordinate.R == 0);
        var topCenter = layout.Center(topTile);
        var asuraBounds = BattleUnitSpriteLayout.Bounds("undead.asura-preta",
            new Point((int)topCenter.X, (int)topCenter.Y));
        // These are the real alpha bounds for the first two unique Asura cels.
        // AssetCatalog draws each in the 171x157 crop produced by GetCroppedDestination.
        var actionDestination = new Rectangle(asuraBounds.Left, asuraBounds.Bottom - 5 - 157, 171, 157);
        var firstCel = ActionFrameLayout.FitToReference(new Rectangle(23, 54, 110, 114),
            new Rectangle(18, 65, 119, 103), actionDestination, cellWidth: 192, cellHeight: 192);
        var thirdCel = ActionFrameLayout.FitToReference(new Rectangle(416, 100, 137, 76),
            new Rectangle(18, 65, 119, 103), actionDestination, cellWidth: 192, cellHeight: 192);
        var mirroredCel = ActionFrameLayout.FitToReference(new Rectangle(416, 100, 137, 76),
            new Rectangle(18, 65, 119, 103), actionDestination, flip: true, cellWidth: 192, cellHeight: 192);
        foreach (var fittedAction in new[] { firstCel, thirdCel, mirroredCel })
        {
            Assert.True(fittedAction.Top >= 0, $"The Asura action pose is clipped at the top: {fittedAction}.");
            Assert.True(fittedAction.Bottom <= 610, $"The Asura action pose overlaps the battle HUD: {fittedAction}.");
            Assert.True(fittedAction.Left >= 0, $"The Asura action pose is clipped at the left: {fittedAction}.");
            Assert.True(fittedAction.Right <= 1280, $"The Asura action pose is clipped at the right: {fittedAction}.");
        }
    }

    [Theory]
    [InlineData(-1, 112)]
    [InlineData(0, 156)]
    public void VisibleSlopeBelongsToHighTileButForegroundKeepsItsTop(int q, int x)
    {
        var layout = new HexLayout();
        var high = new BattleTile(new HexCoord(0, 0), 2);
        var low = new BattleTile(new HexCoord(q, 1), 1);
        BattleTile[] tiles = [high, low];

        Assert.Equal(high.Coordinate, layout.HitTest(new Point(x, 259), tiles));
        Assert.Equal(low.Coordinate, layout.HitTest(new Point(x, 268), tiles));
        Assert.Null(layout.HitTest(new Point(x, 192), tiles));
    }
}
