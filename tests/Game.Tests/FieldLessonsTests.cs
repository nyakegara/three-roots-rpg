using Game.MonoGame.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace Game.Tests;

public sealed class FieldLessonsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
    public void Dispose() => File.Delete(_path);

    [Fact]
    public void SeenTopicSurvivesRestartAndOtherTopicsStillOpen()
    {
        var lessons = new FieldLessons(_path);
        lessons.Open(Lesson.Map);
        lessons.Update(default, false, new KeyboardState(Keys.Enter), default);
        Assert.True(lessons.Visible);
        lessons.Update(default, false, new KeyboardState(Keys.Enter), new KeyboardState(Keys.Enter));
        Assert.True(lessons.Visible);
        lessons.Update(default, false, new KeyboardState(Keys.Enter), default);
        Assert.False(lessons.Visible);
        lessons = new FieldLessons(_path);
        lessons.Open(Lesson.Map);
        Assert.False(lessons.Visible);
        lessons.Open(Lesson.Hire);
        Assert.True(lessons.Visible);
        Assert.Equal(2, lessons.Index);
    }

    [Fact]
    public void SkipAllPreservesManualReplayAndDoesNotAffectGameSaves()
    {
        var lessons = new FieldLessons(_path);
        lessons.Open(Lesson.Map);
        lessons.Update(new Point(550,530), true, default, default);
        lessons = new FieldLessons(_path);
        foreach (var topic in Enum.GetValues<Lesson>())
        {
            lessons.Open(topic);
            Assert.False(lessons.Visible);
        }
        lessons.Open(Lesson.Battle, true);
        Assert.Equal(4, lessons.Index);
        lessons.Update(default, false, new KeyboardState(Keys.Left), default);
        Assert.Equal(3, lessons.Index);
        lessons.Update(default, false, new KeyboardState(Keys.Escape), default);
        Assert.False(lessons.Visible);
    }
}
