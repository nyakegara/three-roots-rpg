using Game.Core.Combat;
using Game.Core.Geometry;
using Game.Core.Persistence;
using Game.MonoGame.Screens;
using Xunit;

namespace Game.Tests;

public class GameplayFeedbackTests
{
    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(2, 1, true)]
    [InlineData(2, 0, true)]
    [InlineData(1, 1, false)]
    [InlineData(0, 1, false)]
    public void ShooterSeesOverLowerObstacles(int height, int obstacle, bool clear)
    {
        HexCoord start = new(0, 0), end = new(2, 0);
        var map = new BattleMap([new BattleTile(start, height),
            new BattleTile(new(1, 0), obstacle, false), new BattleTile(end)]);
        Assert.Equal(clear, BattleRules.HasLineOfSight(start, height, end, 0, map));
    }

    [Fact]
    public void OldAndNewScoresShareRanking()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """[{"CampaignId":"flora","PlayerName":"Liara","Score":1}]""");
            var instant = DateTimeOffset.UtcNow;
            new LeaderboardStore(path).Add(new ScoreEntry("flora", "Liara", 2, "new", instant));
            var scores = new LeaderboardStore(path).GetTop("flora", 2);
            Assert.Equal(instant, scores[0].CompletedAt);
            Assert.Null(scores[1].CompletedAt);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RecruitHelpIsSpecificAndShownOnce()
    {
        var path = Path.GetTempFileName();
        try
        {
            var lessons = new FieldLessons(path);
            lessons.OpenRecruit("human.militia");
            Assert.False(lessons.Visible);
            lessons.OpenRecruit("flora.root-warden");
            Assert.True(lessons.Visible);
            lessons.Update(default, false, new Microsoft.Xna.Framework.Input.KeyboardState(
                Microsoft.Xna.Framework.Input.Keys.Enter), default);
            lessons = new FieldLessons(path);
            lessons.OpenRecruit("flora.root-warden");
            Assert.False(lessons.Visible);
            lessons.OpenRecruit("undead.nachzehrer");
            Assert.True(lessons.Visible);
        }
        finally { File.Delete(path); }
    }
}
