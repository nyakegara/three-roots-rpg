using Game.Core.Campaigns;
using Game.Core.Geometry;
using Game.Core.World;
using Game.Core.Navigation;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

internal enum ExplorationPanelKind { None, Map, Journal }

/// <summary>Read-only campaign reference panels; movement and quest choices stay in ExplorationScreen.</summary>
internal sealed class ExplorationPanels(PixelCanvas canvas, AssetCatalog assets)
{
    public ExplorationPanelKind ActivePanel { get; set; }

    public bool HandleInput(Campaign? campaign, MouseState mouse, bool clicked,
        KeyboardState keyboard, KeyboardState previous)
    {
        bool Pressed(Keys key) => keyboard.IsKeyDown(key) && !previous.IsKeyDown(key);

        if (ActivePanel != ExplorationPanelKind.None)
        {
            var escapePressed = Pressed(Keys.Escape) ||
                                Pressed(Keys.Back);
            if (ActivePanel == ExplorationPanelKind.Journal && HasQuestDetails && escapePressed)
            {
                CloseQuestDetails();
            }
            else if (escapePressed ||
                clicked && ExplorationPanels.CloseButton.Contains(mouse.Position) ||
                ActivePanel == ExplorationPanelKind.Map && Pressed(Keys.M) ||
                ActivePanel == ExplorationPanelKind.Journal && Pressed(Keys.J))
                ActivePanel = ExplorationPanelKind.None;
            else if (ActivePanel == ExplorationPanelKind.Map &&
                     Pressed(Keys.Tab)) MapSidebar = !MapSidebar;
            else if (Pressed(Keys.M)) ActivePanel = ExplorationPanelKind.Map;
            else if (Pressed(Keys.J)) ActivePanel = ExplorationPanelKind.Journal;
            if (ActivePanel == ExplorationPanelKind.Journal)
                UpdateJournalInput(campaign, mouse.Position, mouse.ScrollWheelValue, clicked);
            return true;
        }

        if (Pressed(Keys.M) ||
            clicked && ExplorationHud.MapButton.Contains(mouse.Position))
            ActivePanel = ExplorationPanelKind.Map;
        else if (Pressed(Keys.J) ||
                 clicked && ExplorationHud.JournalButton.Contains(mouse.Position))
            ActivePanel = ExplorationPanelKind.Journal;
        return ActivePanel != ExplorationPanelKind.None;
    }

    public static readonly Rectangle CloseButton = new(1086, 67, 66, 38);
    private static readonly Rectangle MapArea = new(110, 123, 1060, 462);
    private static readonly Color Wood = new(42, 31, 23);
    private static readonly Color Bronze = new(148, 111, 57);
    private static readonly Color Parchment = new(216, 201, 159);
    private static readonly Color Ink = new(55, 42, 29);
    private static readonly Color Gold = new(230, 199, 122);
    private readonly PixelFont _font = new(canvas);
    private Rectangle _displayMapArea = MapArea;
    private string? _selectedQuestId;
    private int _questScrollOffset;
    private int _encounterScrollOffset;
    private int _lastWheelValue;
    private bool _wheelInitialized;
    private static readonly Rectangle QuestDetailsBounds = new(188, 80, 904, 560);
    private static readonly Rectangle QuestDetailsClose = new(1030, 93, 40, 34);

    public bool HasQuestDetails => _selectedQuestId is not null;

    public void CloseQuestDetails() => _selectedQuestId = null;

    public void SelectQuestDetails(string questId) => _selectedQuestId = questId;

    public void UpdateJournalInput(Campaign? campaign, Point pointer, int wheelValue, bool clicked)
    {
        if (campaign is null) return;
        if (!_wheelInitialized)
        {
            _lastWheelValue = wheelValue;
            _wheelInitialized = true;
        }
        else if (wheelValue != _lastWheelValue)
        {
            var delta = wheelValue > _lastWheelValue ? -1 : 1;
            if (pointer.X < 634)
                _questScrollOffset = Math.Clamp(_questScrollOffset + delta,
                    0, Math.Max(0, CampaignJournalEntries.VisibleQuests(campaign).Count -
                        CampaignJournalEntries.QuestVisibleRows));
            else
                _encounterScrollOffset = Math.Clamp(_encounterScrollOffset + delta,
                    0, Math.Max(0, CampaignJournalEntries.VisibleEncounters(campaign).Count - 7));
            _lastWheelValue = wheelValue;
        }

        if (!clicked) return;
        if (_selectedQuestId is not null)
        {
            if (QuestDetailsClose.Contains(pointer) || !QuestDetailsBounds.Contains(pointer))
                _selectedQuestId = null;
            return;
        }

        if (pointer.X is < 128 or > 620 ||
            CampaignJournalEntries.QuestRowAtPointerY(pointer.Y) is not { } row) return;
        var index = _questScrollOffset + row;
        var quests = CampaignJournalEntries.VisibleQuests(campaign);
        if (index >= 0 && index < quests.Count) _selectedQuestId = quests[index].Id;
    }

    public bool MapSidebar { get; set; }

    public void DrawMap(WorldMap map, AdventureMapProjection projection, Campaign? campaign,
        HexCoord heroPosition, MapPosition? adventurePosition = null, bool showNavigation = false, float nightBlend = 0f)
    {
        var large = !MapSidebar;
        var height = large ? 548 : MapArea.Height;
        var aspect = projection.WorldSize.X / projection.WorldSize.Y;
        var width = (int)MathF.Round(height * aspect);
        if (map.Id == "flora-01")
        {
            // The island is much wider than the mainland. Keep all four tile edges aligned.
            width = large ? MapArea.Width : 824;
            height = 2 * (int)MathF.Round(width / aspect / 2);
        }
        _displayMapArea = new Rectangle(large ? (1280 - width) / 2 : MapArea.X,
            large ? 115 + (548 - height) / 2 : MapArea.Y + (MapArea.Height - height) / 2, width, height);
        Frame(map.Id switch { "human-01" => "КАРТА ГРАНИЦЫ", "undead-01" => "ЗАПАДНЫЙ НЕКРОПОЛЬ", _ => "КАРТА ОСТРОВА" }, large);
        var area = _displayMapArea;
        canvas.Rect(area.X - 5, area.Y - 5, area.Width + 10, area.Height + 10, Wood);
        canvas.Frame(area.X - 5, area.Y - 5, area.Width + 10, area.Height + 10, Bronze, 3);
        _font.Draw(large ? "TAB  СВОДКА" : "TAB  КРУПНЕЕ", 877, 80, Ink, 2);
        if (map.Id == "undead-01")
        {
            using var tint = canvas.PushTint(BattleLighting.ExplorationTint(nightBlend));
            assets.TryDraw(canvas, AssetCatalog.Necropolis, _displayMapArea);
        }
        else if (map.Id == "flora-01")
        {
            using var tint = canvas.PushTint(BattleLighting.ExplorationTint(nightBlend));
            var keys = new[] { AssetCatalog.FloraIslandNorthWest, AssetCatalog.FloraIslandNorthEast,
                AssetCatalog.FloraIslandSouthWest, AssetCatalog.FloraIslandSouthEast };
            for (var index = 0; index < keys.Length; index++)
            {
                var column = index % 2;
                var row = index / 2;
                assets.TryDraw(canvas, keys[index], new Rectangle(area.X + column * area.Width / 2,
                    area.Y + row * area.Height / 2, area.Width / 2, area.Height / 2));
            }
        }
        else if (map.Id == "human-01" && assets.HasAsset(AssetCatalog.HumanBorderGround))
        {
            using var tint = canvas.PushTint(BattleLighting.ExplorationTint(nightBlend));
            assets.TryDraw(canvas, AssetCatalog.HumanBorderGround, _displayMapArea);
            HumanBorderArt.DrawDamEdit(canvas, assets, _displayMapArea);
        }
        else canvas.Rect(MapArea.X, MapArea.Y, MapArea.Width, MapArea.Height, new Color(92, 110, 63));

        if (showNavigation && map.Navigation is { } navigation)
        {
            foreach (var region in navigation.WalkableAreas) Outline(region.Points, new Color(255, 217, 112));
            foreach (var hole in navigation.BlockedAreas) Outline(hole.Points, new Color(241, 89, 69));
            foreach (var gate in navigation.Gates.Where(gate => campaign?.IsUnlocked(gate.UnlockId) != true))
                Outline(gate.Points, new Color(164, 160, 231));
            void Outline(IReadOnlyList<MapPosition> points, Color color) => canvas.Outline(points.Select(p =>
            {
                var pixel = MapPixel(projection, projection.FromArt(p));
                return new Vector2(pixel.X, pixel.Y);
            }).ToArray(), color, 2);
        }
        var completedQuests = campaign?.CompletedQuestIds;
        var showAll = showNavigation && map.Id == "undead-01";
        var quests = 0;
        var battles = 0;
        var sites = 0;
        var activeQuestPoints = campaign?.Quests.Where(quest => !completedQuests!.Contains(quest.Id))
            .Where(quest => campaign!.CanAccessQuest(quest.Id))
            .Select(quest => quest.PointOfInterestId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (campaign?.CanVisitFerry == true) activeQuestPoints?.Add("ferryman");
        foreach (var point in map.PointsOfInterest)
        {
            if (point.Id == "root-vault" && (showAll || completedQuests?.Contains(point.Id) == true ||
                activeQuestPoints?.Contains(point.Id) == true))
            {
                var entrance = MapPixel(projection, projection.ProjectPoint(point));
                AdventureMapRenderer.DrawCryptEntrance(canvas, entrance.X, entrance.Y,
                    activeQuestPoints?.Contains(point.Id) == true, 1);
                if (activeQuestPoints?.Contains(point.Id) == true) quests++;
                continue;
            }
            if (!showAll && point.Type.Equals("quest", StringComparison.OrdinalIgnoreCase) &&
                activeQuestPoints is not null && !activeQuestPoints.Contains(point.Id)) continue;
            var encounter = campaign?.Encounters.FirstOrDefault(item => item.PointOfInterestId == point.Id);
            var recruitment = point.Type.Equals("recruitment", StringComparison.OrdinalIgnoreCase);
            if (!showAll && (encounter is not null && !campaign!.CanAccessEncounter(encounter.Id) ||
                recruitment && campaign is not null &&
                (point.RecruitmentSiteId is null || !campaign.CanAccessRecruitmentSite(point.RecruitmentSiteId))))
                continue;
            if (encounter is null && !recruitment && point.Type != "quest") continue;
            var p = MapPixel(projection, projection.ProjectPoint(point));
            if (encounter is not null) battles++;
            else if (recruitment) sites++;
            else quests++;
            var color = encounter is not null ? new Color(189, 67, 53) :
                recruitment ? new Color(103, 157, 87) : Gold;
            if (point.Type == "quest" && activeQuestPoints?.Contains(point.Id) == true)
            {
                QuestPin.Draw(canvas, p.X, p.Y + 4, 1);
                continue;
            }
            var radius = map.Id == "undead-01" ? 5 : 3;
            canvas.Rect(p.X - radius - 1, p.Y - radius - 1, radius * 2 + 3, radius * 2 + 3, Wood);
            canvas.Frame(p.X - radius, p.Y - radius, radius * 2 + 1, radius * 2 + 1, color, 2);
        }

        var hero = adventurePosition is { } position ? MapPixel(projection, projection.FromArt(position))
            : MapPoint(projection, heroPosition, map.GetTile(heroPosition)!.Height);
        canvas.Rect(hero.X - 7, hero.Y - 7, 15, 15, Wood);
        canvas.Frame(hero.X - 5, hero.Y - 5, 11, 11, Gold, 3);
        _font.Draw(map.Id switch { "human-01" => "ЭДРИК", "undead-01" => "МОРВЕН", _ => "ЛИАРА" },
            hero.X > area.Right - 55 ? hero.X - 50 : hero.X + 11, Math.Max(area.Y, hero.Y - 8), Gold, 1);
        if (large)
        {
            Key(155, 679, Gold, "ГЕРОЙ И ЗАДАНИЯ");
            Key(412, 679, new Color(103, 157, 87), "НАЙМ");
            Key(535, 679, new Color(189, 67, 53), "БОЙ");
            _font.Draw("M / ESC  ЗАКРЫТЬ    J  ЗАДАНИЯ", 752, 679, Ink, 2);
        }
        else
        {
            var x = area.Right + 34;
            _font.Draw(showAll ? "ВСЕ ТОЧКИ" : "ДОСТУПНО", x, 159, Ink, 2);
            canvas.Rect(x, 189, 183, 2, Bronze);
            Key(x, 218, Gold, $"ЗАДАНИЯ   {quests}");
            Key(x, 267, new Color(189, 67, 53), $"БОИ       {battles}");
            Key(x, 316, new Color(103, 157, 87), $"НАЙМ      {sites}");
            canvas.Rect(x, 371, 183, 2, Bronze);
            _font.Draw("ПОБЕДЫ", x, 406, Ink, 2);
            _font.Draw($"{campaign?.CompletedBattleCount ?? 0}", x, 440, Ink, 3);
            _font.Draw(campaign?.IsNight == true ? "НОЧЬ" : "ДЕНЬ", x, 536, Ink, 2);
        }

        void Key(int x, int y, Color color, string label)
        {
            canvas.Rect(x, y, 14, 14, Wood);
            canvas.Frame(x + 2, y + 2, 10, 10, color, 2);
            _font.Draw(label, x + 24, y, Ink, 2);
        }
    }

    public void DrawJournal(Campaign? campaign, WorldMap map)
    {
        Frame("ЗАДАНИЯ И ПОХОД");
        if (campaign is null)
        {
            _font.Draw("КАМПАНИЯ НЕ ЗАГРУЖЕНА", 154, 156, Ink, 2);
            return;
        }

        canvas.Rect(634, 129, 2, 450, Bronze);
        _font.Draw("РЕШЕНИЯ", 144, 137, Ink, 2);
        _font.Draw("СРАЖЕНИЯ", 666, 137, Ink, 2);
        var quests = CampaignJournalEntries.VisibleQuests(campaign);
        var encounters = CampaignJournalEntries.VisibleEncounters(campaign);
        const int questVisibleRows = CampaignJournalEntries.QuestVisibleRows;
        const int encounterVisibleRows = 7;
        for (var row = 0; row < questVisibleRows && _questScrollOffset + row < quests.Count; row++)
        {
            var quest = quests[_questScrollOffset + row];
            var y = CampaignJournalEntries.QuestListTop + row * CampaignJournalEntries.QuestRowPitch;
            var title = quest.IsOptional ? $"ПОБОЧНОЕ: {quest.Title}" : quest.Title;
            var selected = quest.Id == _selectedQuestId;
            if (selected) canvas.Rect(132, y - 4, 486, 48, new Color(189, 170, 127));
            DrawWrapped(title, 144, y, 39, 2, Ink, 1, 2);
            if (campaign.SelectedChoiceIds.ContainsKey(quest.Id))
            {
                _font.Draw("РЕШЕНИЕ ПРИНЯТО", 145, y + 34, new Color(77, 92, 49), 1);
            }
            else _font.Draw("ОТКРЫТО - НАЖМИТЕ ДЛЯ СВОДКИ", 145, y + 34, new Color(124, 91, 53), 1);
        }

        for (var row = 0; row < encounterVisibleRows && _encounterScrollOffset + row < encounters.Count; row++)
        {
            var encounter = encounters[_encounterScrollOffset + row];
            var y = 176 + row * 50;
            var finished = campaign.CompletedEncounterIds.Contains(encounter.Id);
            DrawWrapped(encounter.Name, 666, y, 38, 2, Ink, 1, 2);
            _font.Draw(finished ? "ПОБЕДА" : "ДОСТУПНО", 667, y + 32,
                finished ? new Color(76, 113, 55) : new Color(158, 74, 49), 1);
            canvas.Rect(664, y + 44, 472, 1, Bronze * 0.44f);
        }

        if (map.Id == "flora-01")
        {
            _font.Draw("СЕЙЧАС", 145, 419, SoftInk, 2);
            DrawWrapped(CampaignJournalEntries.IslandObjective(campaign), 145, 451, 38, 2, Ink, 1, 4);
        }
        if (quests.Count > questVisibleRows)
            _font.Draw($"ЗАДАНИЯ {_questScrollOffset + 1}-{Math.Min(_questScrollOffset + questVisibleRows, quests.Count)}/{quests.Count} - КОЛЕСО", 144, 555, SoftInk, 1);
        if (encounters.Count > encounterVisibleRows)
            _font.Draw($"БОИ {_encounterScrollOffset + 1}-{Math.Min(_encounterScrollOffset + encounterVisibleRows, encounters.Count)}/{encounters.Count} - КОЛЕСО", 666, 555, SoftInk, 1);
        _font.Draw($"ПОБЕД: {campaign.CompletedEncounterIds.Count}/{encounters.Count}   " +
            $"ЗОЛОТО: {campaign.Hero.Gold}   РЕПУТАЦИЯ: {campaign.Hero.Reputation}", 145, 599, Ink, 2);
        if (_selectedQuestId is not null) DrawQuestDetails(campaign, map);
    }

    private void DrawQuestDetails(Campaign campaign, WorldMap map)
    {
        var quest = CampaignJournalEntries.VisibleQuests(campaign)
            .FirstOrDefault(candidate => candidate.Id == _selectedQuestId);
        if (quest is null) { _selectedQuestId = null; return; }
        canvas.Rect(QuestDetailsBounds.X, QuestDetailsBounds.Y, QuestDetailsBounds.Width,
            QuestDetailsBounds.Height, Wood);
        canvas.Frame(QuestDetailsBounds.X, QuestDetailsBounds.Y, QuestDetailsBounds.Width,
            QuestDetailsBounds.Height, Bronze, 4);
        canvas.Rect(QuestDetailsBounds.X + 10, QuestDetailsBounds.Y + 10,
            QuestDetailsBounds.Width - 20, QuestDetailsBounds.Height - 20, Parchment);
        canvas.Frame(QuestDetailsBounds.X + 10, QuestDetailsBounds.Y + 10,
            QuestDetailsBounds.Width - 20, QuestDetailsBounds.Height - 20, new Color(88, 64, 36), 2);
        _font.Draw("СВОДКА ЗАДАНИЯ", QuestDetailsBounds.X + 32, QuestDetailsBounds.Y + 25, Ink, 2);
        canvas.Rect(QuestDetailsBounds.X + 30, QuestDetailsBounds.Y + 55,
            QuestDetailsBounds.Width - 60, 2, Bronze);
        canvas.Rect(QuestDetailsClose.X, QuestDetailsClose.Y, QuestDetailsClose.Width,
            QuestDetailsClose.Height, Wood);
        canvas.Frame(QuestDetailsClose.X, QuestDetailsClose.Y, QuestDetailsClose.Width,
            QuestDetailsClose.Height, Bronze, 2);
        _font.Draw("X", QuestDetailsClose.X + 14, QuestDetailsClose.Y + 8, Gold, 2);

        var title = quest.IsOptional ? $"ПОБОЧНОЕ: {quest.Title}" : quest.Title;
        _font.Draw(title, QuestDetailsBounds.X + 34, QuestDetailsBounds.Y + 76, Ink, 2);
        var point = quest.PointOfInterestId is null ? null : map.PointsOfInterest
            .FirstOrDefault(candidate => candidate.Id == quest.PointOfInterestId);
        var objective = campaign.CompletedQuestIds.Contains(quest.Id)
            ? "ЗАДАНИЕ ВЫПОЛНЕНО. ВЫБРАННОЕ РЕШЕНИЕ СОХРАНЕНО."
            : point is null ? "ЦЕЛЬ: ИЗУЧИТЬ СВЕДЕНИЯ И ВЫБРАТЬ РЕШЕНИЕ."
            : $"ЦЕЛЬ: ДОБРАТЬСЯ ДО {point.Name.ToUpperInvariant()} И ВЫБРАТЬ РЕШЕНИЕ.";
        if (map.Id == "flora-01" && campaign.SelectedChoiceIds.TryGetValue(quest.Id, out var decision))
            objective = CampaignJournalEntries.IslandOutcome(campaign, quest.Id, decision) ?? objective;
        var objectiveY = QuestDetailsBounds.Y + 108;
        var objectiveLines = Math.Max(1, Wrap(objective, 69).Count);
        DrawWrapped(objective, QuestDetailsBounds.X + 34, objectiveY,
            69, 2, new Color(91, 75, 43), 1, 2);
        var narrativeY = objectiveY + objectiveLines * 20 + 10;
        var narrativeLines = Wrap(quest.Narrative, 69).Count;
        DrawWrapped(quest.Narrative, QuestDetailsBounds.X + 34, narrativeY,
            69, 2, Ink, 1);
        if (campaign.SelectedChoiceIds.TryGetValue(quest.Id, out var selectedChoiceId))
        {
            var choice = quest.GetChoice(selectedChoiceId);
            var choiceY = narrativeY + narrativeLines * 20 + 10;
            DrawWrapped("РЕШЕНИЕ: " + SelectedChoiceSummary(quest.Id, selectedChoiceId,
                    choice?.Description),
                QuestDetailsBounds.X + 34, choiceY, 69, 2,
                new Color(77, 92, 49), 1, 3);
        }
        _font.Draw("ESC / X: ЗАКРЫТЬ СВОДКУ", QuestDetailsBounds.X + 34,
            QuestDetailsBounds.Y + 530, new Color(82, 62, 38), 1);
    }

    private static string SelectedChoiceSummary(string questId, string choiceId, string? description) =>
        (questId, choiceId) switch
        {
            ("old-customs", "stand-with-living") =>
                "ВЫБРАНЫ ЛЮДИ. ЖИВОЙ ОТРЯД СОХРАНЁН. ЦЕЛЬ: ЗАПАДНЫЙ НЕКРОПОЛЬ.",
            ("old-customs", "raise-watch") =>
                "ВЫБРАНА МОРВЕН. ЖИВЫЕ УШЛИ С БЕЖЕНЦАМИ. АРМИЯ: 8 УТБУРДОВ, 7 СИЛАТОВ, 4 ВЕТАЛЫ. ПУТЬ ЧЕРЕЗ ПЛОТИНУ.",
            ("bell-house", _) => "ПОКАЗАНИЯ ЗАПИСАНЫ. ЦЕЛЬ: РАСЧИСТИТЬ ЗАТОПЛЕННЫЙ ТРАКТ И ЛОДОЧНЫЙ СПУСК. ПОТОМ — СТАРАЯ ТАМОЖНЯ.",
            ("dam-approach", _) => "НИЖНЯЯ ТРОПА ОТМЕЧЕНА. ЦЕЛЬ: СТРАЖА У ПЛОТИНЫ.",
            _ => description ?? "ЗАПИСЬ СОХРАНЕНА."
        };

    private void Frame(string title, bool large = false)
    {
        canvas.Rect(0, 0, 1280, 720, Color.Black * 0.58f);
        var h = large ? 662 : 622;
        canvas.Rect(75, 49, 1130, h, Wood);
        canvas.Frame(75, 49, 1130, h, Bronze, 4);
        canvas.Rect(86, 60, 1108, h - 22, Parchment);
        canvas.Frame(86, 60, 1108, h - 22, new Color(88, 64, 36), 2);
        _font.Draw(title, 123, 79, Ink, 3);
        if (!large) canvas.Rect(122, 112, 1037, 3, Bronze);
        canvas.Rect(CloseButton.X, CloseButton.Y, CloseButton.Width, CloseButton.Height, Wood);
        canvas.Frame(CloseButton.X, CloseButton.Y, CloseButton.Width, CloseButton.Height, Bronze, 2);
        _font.Draw("X", CloseButton.X + 26, CloseButton.Y + 11, Gold, 2);
        if (!large) _font.Draw("ESC: ЗАКРЫТЬ   M: КАРТА   J: ЗАДАНИЯ", 690, 631, Ink, 2);
    }

    private void DrawWrapped(string text, int x, int y, int columns, int scale,
        Color color, int lineStepMultiplier, int maxLines = int.MaxValue)
    {
        var lines = Wrap(text, columns);
        if (lines.Count > maxLines && maxLines > 0)
        {
            lines = lines.Take(maxLines).ToList();
            lines[^1] = lines[^1].TrimEnd('.', ' ') + "..";
        }
        var lineHeight = 10 * scale * lineStepMultiplier;
        for (var index = 0; index < lines.Count; index++)
            _font.Draw(lines[index], x, y + index * lineHeight, color, scale);
    }

    private static List<string> Wrap(string text, int columns)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var lines = new List<string>();
        var line = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + word.Length + 1 > columns)
            {
                lines.Add(line);
                line = string.Empty;
            }
            line += (line.Length == 0 ? string.Empty : " ") + word;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    private Point MapPoint(AdventureMapProjection projection, HexCoord coordinate, int height)
    {
        var projected = projection.Project(coordinate, height);
        return MapPixel(projection, projected);
    }

    private Point MapPixel(AdventureMapProjection projection, System.Numerics.Vector2 projected)
    {
        return new Point(_displayMapArea.X + Math.Clamp((int)(projected.X / projection.WorldSize.X * _displayMapArea.Width), 0, _displayMapArea.Width),
            _displayMapArea.Y + Math.Clamp((int)(projected.Y / projection.WorldSize.Y * _displayMapArea.Height), 0, _displayMapArea.Height));
    }

    private static readonly Color SoftInk = new(87, 69, 42);
}
