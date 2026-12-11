using System.Text.Json;
using Xunit;

namespace Game.Tests.Content;

public sealed class HumanCampaignDialogueTests
{
    [Fact]
    public void BellHouseAndOldCustomsDialoguesExplainThePeopleAndTheirChoices()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "content", "campaigns", "human-01.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var quests = document.RootElement.GetProperty("quests").EnumerateArray()
            .ToDictionary(quest => quest.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var bellHouse = quests["bell-house"];
        var bellDialogue = bellHouse.GetProperty("narrative").GetString()!;
        Assert.Contains("Дом колокола стал убежищем", bellDialogue);
        Assert.Contains("Почему не ударили в колокол?", bellDialogue);
        Assert.Contains("Ночью мёртвые напали", bellDialogue);
        Assert.Contains("В старой таможне список вывоза", bellDialogue);
        Assert.True(bellDialogue.Length >= 400);

        var oldCustoms = quests["old-customs"];
        var customsDialogue = oldCustoms.GetProperty("narrative").GetString()!;
        var morwenIntroduction = customsDialogue.IndexOf("Морвен, собирательница забытых имён", StringComparison.Ordinal);
        var firstMorwenLine = customsDialogue.IndexOf("Морвен:", StringComparison.Ordinal);
        Assert.True(morwenIntroduction >= 0 && morwenIntroduction < firstMorwenLine,
            "Morwen's role should be introduced before she speaks.");
        Assert.Contains("второй описью", customsDialogue);
        Assert.Contains("не прошу тебя считать их невиновными", customsDialogue);
        Assert.DoesNotContain("Сверю обе описи", customsDialogue);
        Assert.Contains("Решение за мной", customsDialogue);
        Assert.Contains("пройдём пост", quests["dam-approach"].GetProperty("narrative").GetString());
        Assert.True(customsDialogue.Length >= 650);

        var choices = oldCustoms.GetProperty("choices").EnumerateArray()
            .ToDictionary(choice => choice.GetProperty("id").GetString()!, StringComparer.Ordinal);
        Assert.Contains("вывести жителей", choices["stand-with-living"].GetProperty("description").GetString());
        Assert.Contains("8 утбурдов, 7 силатов и 4 веталы",
            choices["raise-watch"].GetProperty("description").GetString());
    }
}
