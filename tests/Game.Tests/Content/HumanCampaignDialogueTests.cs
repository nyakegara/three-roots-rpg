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
        Assert.Contains(bellLines, line => line.Contains("Детей я увела на чердак", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("Улицы отрезало", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("увели кормчего", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("судовом журнале у разбитой лодки", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("В таможне лежит другой список", StringComparison.Ordinal));
        Assert.Contains(bellLines, line => line.Contains("кого записали на лодку", StringComparison.Ordinal));
        Assert.Contains("затопленный тракт, затем лодочный спуск",
            bellHouse.GetProperty("choices")[0].GetProperty("description").GetString()!);

        var oldCustoms = quests["old-customs"];
        var customsLines = ReadDialogueLines(oldCustoms);
        var customsSummary = oldCustoms.GetProperty("narrative").GetString()!;
        Assert.Contains("почему из него выпали верхние дворы", customsSummary);
        Assert.DoesNotContain("Морвен", customsSummary);
        Assert.DoesNotContain("пограничников", customsSummary);
        var morwenLine = oldCustoms.GetProperty("dialogue").GetProperty("lines").EnumerateArray()
            .Select((line, index) => (line, index))
            .First(entry => entry.line.GetProperty("speakerId").GetString() == "morwen");
        Assert.Equal(3, morwenLine.index);
        Assert.Contains("Меня зовут Морвен", morwenLine.line.GetProperty("text").GetString());
        Assert.Contains(customsLines, line => line.Contains("Хочу вернуть их имена родным", StringComparison.Ordinal));
        Assert.Contains(customsLines, line => line.Contains("подписи под приказом", StringComparison.Ordinal));
        Assert.Contains(customsLines, line => line.Contains("Не прошу их оправдать", StringComparison.Ordinal));
        Assert.Contains(customsLines, line => line.Contains("Кормчего увели", StringComparison.Ordinal));
        Assert.Contains(customsLines, line => line.Contains("Выбор мой", StringComparison.Ordinal));
        Assert.Contains(ReadDialogueLines(quests["dam-approach"]),
            line => line.Contains("Она выведет прямо к нему", StringComparison.Ordinal));
        var pilotLines = ReadDialogueLines(quests["boat-manifest"]);
        Assert.Contains(pilotLines, line => line.Contains("Кто поднялся на борт, я не отмечал", StringComparison.Ordinal));
        Assert.Contains(pilotLines, line => line.Contains("С берега сказали", StringComparison.Ordinal));
        Assert.DoesNotContain(pilotLines, line => line.Contains("Лоцман пропал", StringComparison.Ordinal));

        var choices = oldCustoms.GetProperty("choices").EnumerateArray()
            .ToDictionary(choice => choice.GetProperty("id").GetString()!, StringComparer.Ordinal);
        Assert.Contains("вывести жителей", choices["stand-with-living"].GetProperty("description").GetString());
        Assert.Contains("8 утбурдов, 7 силатов и 4 веталы",
            choices["raise-watch"].GetProperty("description").GetString());
        Assert.Contains("Откроется наём нежити",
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
