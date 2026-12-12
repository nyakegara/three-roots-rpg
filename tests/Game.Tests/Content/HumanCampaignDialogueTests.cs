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
        var bellLines = ReadDialogueLines(bellHouse);
        Assert.Contains(bellLines, line => line.Contains("Дом колокола стал убежищем", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("Почему не ударили в колокол?", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("Ночью мёртвые напали", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("В старой таможне", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("Список пассажиров", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("кого записали на лодку", StringComparison.Ordinal));

        var oldCustoms = quests["old-customs"];
        var customsLines = ReadDialogueLines(oldCustoms);
        var customsSummary = oldCustoms.GetProperty("narrative").GetString()!;
        Assert.Contains("Сопоставить его со свидетельствами", customsSummary);
        Assert.DoesNotContain("Морвен", customsSummary);
        Assert.DoesNotContain("пограничников", customsSummary);
        var morwenLine = oldCustoms.GetProperty("dialogue").GetProperty("lines").EnumerateArray()
            .Select((line, index) => (line, index))
            .First(entry => entry.line.GetProperty("speakerId").GetString() == "morwen");
        Assert.Equal(3, morwenLine.index);
        Assert.Contains("Морвен. Я слышала", morwenLine.line.GetProperty("text").GetString());
        Assert.Contains(customsLines, line => line.Contains("Собираю имена, которые не попали", StringComparison.Ordinal));
        Assert.Contains(customsLines, line => line.Contains("вторая опись погибших у затвора", StringComparison.Ordinal));
        Assert.Contains(customsLines, line => line.Contains("Не прошу считать их невиновными", StringComparison.Ordinal));
        Assert.DoesNotContain(customsLines, line => line.Contains("Сверю обе описи", StringComparison.Ordinal));
        Assert.Contains(customsLines, line => line.Contains("Решение за мной", StringComparison.Ordinal));
        Assert.Contains(ReadDialogueLines(quests["dam-approach"]),
            line => line.Contains("не выведет за его спину", StringComparison.Ordinal));
        var pilotLines = ReadDialogueLines(quests["boat-manifest"]);
        Assert.Contains(pilotLines, line => line.Contains("О нападении слышал. Сам видел", StringComparison.Ordinal));
        Assert.DoesNotContain(pilotLines, line => line.Contains("кто сел на борт", StringComparison.Ordinal));

        var choices = oldCustoms.GetProperty("choices").EnumerateArray()
            .ToDictionary(choice => choice.GetProperty("id").GetString()!, StringComparer.Ordinal);
        Assert.Contains("вывести жителей", choices["stand-with-living"].GetProperty("description").GetString());
        Assert.Contains("8 утбурдов, 7 силатов и 4 веталы",
            choices["raise-watch"].GetProperty("description").GetString());
    }

    [Fact]
    public void EveryHumanChapterDialogueHasBetweenTwoAndThreeTimesItsOriginalLineCount()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "content", "campaigns", "human-01.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var quests = document.RootElement.GetProperty("quests").EnumerateArray()
            .ToDictionary(quest => quest.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var originalLineCounts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["citadel-briefing"] = 4,
            ["bell-house"] = 8,
            ["old-customs"] = 11,
            ["dam-approach"] = 4,
            ["refugee-roll"] = 3,
            ["boat-manifest"] = 5,
            ["sluice-register"] = 4
        };

        foreach (var (questId, originalCount) in originalLineCounts)
        {
            var actualCount = quests[questId].GetProperty("dialogue").GetProperty("lines").GetArrayLength();
            Assert.InRange(actualCount, originalCount * 2, originalCount * 3);
        }
    }

    private static string[] ReadDialogueLines(JsonElement quest) =>
        quest.GetProperty("dialogue").GetProperty("lines").EnumerateArray()
            .Select(line => line.GetProperty("text").GetString()!)
            .ToArray();
}
