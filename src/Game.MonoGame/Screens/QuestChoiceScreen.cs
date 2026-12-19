using Game.Core.Campaigns;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Game.MonoGame.Screens;

/// <summary>Visual-novel scene with a location background, visible cast, speaker portrait and choices.</summary>
internal sealed class QuestChoiceScreen
{
    private const int PanelY = 426;
    private const int PanelHeight = 278;
    private const int ChoiceViewportTop = 470;
    private const int ChoiceViewportBottom = 664;
    private const int ChoiceX = 232;
    private const int ChoiceWidth = 986;
    private const int ChoiceColumns = CampaignTextLayout.ChoiceColumns;
    private const int MaxDialogueLinesPerPage = 8;
    private const int MaxCastMembers = 9;
    private readonly IReadOnlyList<DialogueParticipant> _foreground;
    private readonly DialogueParticipant? _choir;
    private const int DialogueColumns = 82;
    private const int ActorDisplayScale = 2;
    private const int ActorDisplayWidth = 224;
    private const int ActorDisplayHeight = 288;
    private const int ActorBaseline = PanelY;
    private static readonly Color Wood = new(44, 31, 22);
    private static readonly Color Bronze = new(148, 111, 57);
    private static readonly Color Gold = new(226, 196, 125);
    private static readonly Color Parchment = new(217, 203, 161);
    private static readonly Color Ink = new(52, 42, 28);
    private static readonly Rectangle ContinueBounds = new(1136, 653, 88, 30);
    private readonly PixelCanvas _canvas;
    private readonly PixelFont _font;
    private readonly AssetCatalog _assets;
    private readonly Quest _quest;
    private readonly QuestDialoguePlayback _playback;
    private readonly Action<string> _choose;
    private readonly Action _cancel;
    private readonly ChoiceLayout[] _choiceLayouts;
    private MouseState _previousMouse;
    private KeyboardState _previousKeyboard;
    private int _choiceOffset;
    private int _selectedChoiceIndex;
    private int _dialoguePageIndex;
    private bool _closed;
    private string? _pending;

    public QuestChoiceScreen(PixelCanvas canvas, AssetCatalog assets, Quest quest,
        Action<string> choose, Action cancel, MouseState initialMouse, KeyboardState initialKeyboard)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(quest);
        _canvas = canvas;
        _font = new PixelFont(canvas);
        _assets = assets;
        _quest = quest;
        _choose = choose;
        _cancel = cancel;
        _previousMouse = initialMouse;
        _previousKeyboard = initialKeyboard;
        var dialogue = quest.Dialogue ?? new QuestDialogue("scene.fallback",
            [new DialogueParticipant("narrator", "Рассказчик", string.Empty)],
            [new DialogueLine("narrator", string.IsNullOrWhiteSpace(quest.Narrative)
                ? quest.Title : quest.Narrative)]);
        if (dialogue.Participants.Count > MaxCastMembers)
            throw new ArgumentException($"A dialogue scene supports at most {MaxCastMembers} participants.",
                nameof(quest));
        var actorSpriteCount = dialogue.Participants.Count(participant =>
            !string.IsNullOrWhiteSpace(participant.ActorSpriteKey));
        if (actorSpriteCount > 0 && actorSpriteCount != dialogue.Participants.Count)
            throw new ArgumentException("A visual-novel scene must define actor sprites for its full cast.",
                nameof(quest));
        _choir = dialogue.Participants.FirstOrDefault(p => p.Id == "choir" && p.ActorSpriteKey == "vn.actor.choir");
        _foreground = dialogue.Participants.Where(p => p != _choir).ToArray();
        if (actorSpriteCount > 0 && _foreground.Count > 3)
            throw new ArgumentException("Visual-novel actor sprites support at most 3 participants per scene.",
                nameof(quest));
        _playback = new QuestDialoguePlayback(quest, dialogue);
        _choiceLayouts = quest.Choices.Select((choice, index) =>
        {
            var lineCount = CampaignTextLayout.Wrap(choice.Description, ChoiceColumns).Count;
            if (lineCount > CampaignTextLayout.ChoiceMaxLines)
                throw new ArgumentException($"Choice '{choice.Id}' exceeds the visible text limit.", nameof(quest));
            var height = Math.Max(68, lineCount * 20 + 16);
            return new ChoiceLayout(index, choice.Id, choice.Description, height);
        }).ToArray();
    }

    internal void PrepareChoicePreview() => _playback.FastForwardToChoices();
    internal void PrepareDialogueLinePreview(int lineIndex)
    {
        if ((uint)lineIndex >= _playback.Dialogue.Lines.Count)
            throw new ArgumentOutOfRangeException(nameof(lineIndex));
        while (_playback.LineIndex < lineIndex) _playback.Advance();
    }
    internal int DialoguePageIndex => _dialoguePageIndex;
    internal bool ChoicesVisible => _playback.ChoicesVisible;
    internal int ChoiceOffset => _choiceOffset;
    internal int SelectedChoiceIndex => _selectedChoiceIndex;
    internal int ChoiceCount => _choiceLayouts.Length;
    internal DialogueParticipant? CurrentSpeaker => _playback.CurrentSpeaker;

    public void Update(MouseState mouse, KeyboardState keyboard)
    {
        if (_closed)
        {
            _previousMouse = mouse;
            _previousKeyboard = keyboard;
            return;
        }

        if (Pressed(keyboard, Keys.Escape) || Pressed(keyboard, Keys.Back))
        {
            _closed = true;
            if (_pending is null) _cancel();
            else _choose(_pending);
            RememberInput(mouse, keyboard);
            return;
        }

        var wheelDelta = mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue;
        if (_playback.ChoicesVisible && wheelDelta != 0)
        {
            var direction = -Math.Sign(wheelDelta);
            _choiceOffset = Math.Clamp(_choiceOffset + direction, 0,
                Math.Max(0, _choiceLayouts.Length - 1));
            _selectedChoiceIndex = Math.Clamp(_selectedChoiceIndex + direction, 0,
                Math.Max(0, _choiceLayouts.Length - 1));
            EnsureSelectionVisible();
        }

        if (!_playback.ChoicesVisible)
        {
            if (Pressed(keyboard, Keys.Enter) || Pressed(keyboard, Keys.Space) ||
                Pressed(keyboard, Keys.Right) || Clicked(mouse))
                AdvanceDialogue();
        }
        else
        {
            if (Pressed(keyboard, Keys.Up))
                _selectedChoiceIndex = Math.Max(0, _selectedChoiceIndex - 1);
            if (Pressed(keyboard, Keys.Down))
                _selectedChoiceIndex = Math.Min(_choiceLayouts.Length - 1, _selectedChoiceIndex + 1);

            for (var index = 0; index < _choiceLayouts.Length; index++)
            {
                if (index < 9 && Pressed(keyboard, (Keys)((int)Keys.D1 + index)))
                {
                    SelectChoice(index);
                    break;
                }
            }
            if (!_closed && Pressed(keyboard, Keys.Enter)) SelectChoice(_selectedChoiceIndex);

            if (!_closed && Clicked(mouse))
            {
                var visible = GetVisibleChoices();
                var hit = visible.FirstOrDefault(choice => choice.Bounds.Contains(mouse.X, mouse.Y));
                if (hit is not null) SelectChoice(hit.Index);
            }

            EnsureSelectionVisible();
        }

        RememberInput(mouse, keyboard);
    }

    public void Draw()
    {
        if (_playback.LineIndex == 0 && _playback.CurrentLine is { } line &&
            _quest.Id is "bell-house" or "old-customs")
        {
            var art = _quest.Id == "bell-house" ? "cut.bell" : "cut.customs";
            if (_assets.HasAsset(art))
            {
                StoryFrame.Draw(_canvas, _assets, _font, art, _playback.CurrentSpeaker!.Name,
                    line.Text, "ENTER — ДАЛЬШЕ");
                return;
            }
        }
        if (ShowingChoirCloseUp)
        {
            StoryFrame.Draw(_canvas, _assets, _font, "cut.voices", _playback.CurrentSpeaker!.Name,
                _playback.CurrentLine!.Text, "ENTER — ДАЛЬШЕ");
            return;
        }
        DrawBackground();
        DrawHeader();
        DrawCast();
        DrawDialoguePanel();
    }

    internal bool ShowingChoirCloseUp => _quest.Id == "last-refrain" &&
        _playback.LineIndex is 8 or 9 && _playback.CurrentLine is not null;

    private void DrawBackground()
    {
        var backgroundKey = _playback.Dialogue.BackgroundKey;
        var backgroundBounds = new Rectangle(0, 0, 1280, 720);
        var stageBackgroundKey = _playback.Dialogue.StageBackgroundKey;
        var hasSceneBackground = false;
        if (!string.IsNullOrWhiteSpace(stageBackgroundKey))
        {
            hasSceneBackground = _assets.TryDrawIntegerScaled(_canvas, stageBackgroundKey, backgroundBounds,
                ActorDisplayScale);
            if (!hasSceneBackground)
                hasSceneBackground = _assets.TryDraw(_canvas, backgroundKey, backgroundBounds);
        }
        else
            hasSceneBackground = _assets.TryDraw(_canvas, backgroundKey, backgroundBounds);
        _canvas.Rect(0, 0, 1280, 720, Color.Black * (hasSceneBackground ? 0.08f : 0.46f));
        _canvas.Rect(0, 0, 1280, 70, new Color(29, 22, 18) * 0.86f);
        _canvas.Rect(28, 62, 1224, 2, Bronze);
    }

    private void DrawHeader()
    {
        var title = _quest.IsOptional ? $"ПОБОЧНАЯ СЦЕНА - {_quest.Title}" : _quest.Title;
        var maximumColumns = 80;
        var lines = WrapText(title.ToUpperInvariant(), maximumColumns);
        _font.Draw(lines[0], 38, 22, Gold, 2);
        if (lines.Count > 1) _font.Draw(lines[1], 38, 45, Gold, 1);
        var location = _playback.Dialogue.BackgroundKey switch
        {
            "menu.0" => "ВОСТОЧНЫЙ БЕРЕГ",
            AssetCatalog.BattlefieldForestDay => _quest.Id == "pasture-choice" ? "ПАСТБИЩЕ" : "ВЫЖЖЕННАЯ РОЩА",
            AssetCatalog.BattlefieldForestNight => "ГРИБНАЯ РОЩА",
            AssetCatalog.HumanCitadelScene => "ЦИТАДЕЛЬ",
            AssetCatalog.HumanBellHouseScene => "ДОМ КОЛОКОЛА",
            AssetCatalog.HumanOldCustomsScene => "СТАРАЯ ТАМОЖНЯ",
            AssetCatalog.HumanDamApproachScene => "НИЖНЯЯ ПЛОТИНА",
            AssetCatalog.HumanRefugeeRollScene => "СПИСОК ЭВАКУАЦИИ",
            AssetCatalog.HumanBoatManifestScene => "НИЖНЯЯ КОСА",
            AssetCatalog.HumanSluiceRegisterScene => "ШКАЛА ЗАТВОРА",
            AssetCatalog.UndeadNameGardenScene => "ВОСТОЧНЫЙ НЕКРОПОЛЬ",
            AssetCatalog.UndeadCryptScene => "СКЛЕПЫ ПОД СТЕНОЙ",
            AssetCatalog.UndeadGroveScene => "ЗАПАДНАЯ РОЩА",
            AssetCatalog.UndeadPierScene => "СТАРАЯ ПРИСТАНЬ",
            _ => string.Empty
        };
        if (location.Length > 0) _font.Draw(location, 1000, 28, new Color(202, 180, 130), 1);
    }

    private void DrawCast()
    {
        var visibleLine = Math.Min(_playback.LineIndex, _playback.Dialogue.Lines.Count - 1);
        var currentSpeaker = _playback.Dialogue.Lines[visibleLine].SpeakerId;
        var participants = _foreground;
        if (_choir is not null && visibleLine >= _choir.VisibleFromLine)
            _assets.TryDraw(_canvas, _choir.ActorSpriteKey!, new Rectangle(12, 65, 480, 240),
                currentSpeaker == _choir.Id ? 0.82f : 0.52f);
        var hasStageSprites = participants.Any(participant =>
            !string.IsNullOrWhiteSpace(participant.ActorSpriteKey));
        if (hasStageSprites)
        {
            for (var index = 0; index < participants.Count; index++)
            {
                var participant = participants[index];
                if (participant.VisibleFromLine > visibleLine) continue;
                var (bounds, scale) = StagePlacement(index, participants.Count, participant.ActorSpriteKey);
                var flipHorizontally = ShouldFlipStageActor(index, participants,
                    currentSpeaker == _choir?.Id ? "morwen" : currentSpeaker);
                if (participant.Id == currentSpeaker)
                {
                    var drewSprite = DrawStageActor(participant.ActorSpriteKey, bounds, scale, flipHorizontally);
                    if (!drewSprite && !_assets.HasAsset(participant.ActorSpriteKey) &&
                        !string.IsNullOrWhiteSpace(participant.PortraitKey))
                        _assets.TryDrawCropped(_canvas, participant.PortraitKey, bounds, flipHorizontally);
                }
                else
                {
                    using (_canvas.PushTint(new Color(154, 154, 170)))
                    {
                    var drewSprite = DrawStageActor(participant.ActorSpriteKey, bounds, scale, flipHorizontally);
                        if (!drewSprite && !_assets.HasAsset(participant.ActorSpriteKey) &&
                            !string.IsNullOrWhiteSpace(participant.PortraitKey))
                            _assets.TryDrawCropped(_canvas, participant.PortraitKey, bounds, flipHorizontally);
                    }
                }
            }
            return;
        }

        // Legacy dialogues keep their established portrait grid until they receive a coordinated cast set.
        var legacyCast = participants.Where(participant => participant.VisibleFromLine <= visibleLine).ToArray();
        for (var index = 0; index < legacyCast.Length; index++)
        {
            var participant = legacyCast[index];
            if (string.IsNullOrWhiteSpace(participant.PortraitKey)) continue;
            var bounds = LegacyActorBounds(index, legacyCast.Length);
            if (participant.Id == currentSpeaker)
            {
                _assets.TryDrawCropped(_canvas, participant.PortraitKey, bounds);
            }
            else
                using (_canvas.PushTint(new Color(154, 154, 170)))
                    _assets.TryDrawCropped(_canvas, participant.PortraitKey, bounds);
        }
    }

    internal static (Rectangle Bounds, int Scale) StagePlacement(int index, int count, string? key)
    {
        var slot = ActorBounds(index, count);
        if (key == "unit.flora.thorn-guard")
            return (new Rectangle(slot.Center.X - 236, PanelY - 358, 472, 496), 1);
        if (key == "unit.human.militia")
            return (new Rectangle(slot.Center.X - 161, PanelY - 324, 322, 324), 1);
        if (key == AssetCatalog.FloraHero)
        {
            // Keep the staff visible and hide the lower quarter behind the panel.
            const int floraWidth = 360;
            const int floraHeight = 480;
            return (new Rectangle(slot.Center.X - floraWidth / 2, PanelY - floraHeight * 3 / 4,
                floraWidth, floraHeight), 1);
        }
        if (count > 3 || key is not ("vn.actor.commander" or "vn.actor.caretaker" or
            "vn.actor.mother" or "vn.actor.watchman" or "vn.actor.ferryman" or "vn.actor.gardener" or
            "vn.actor.morwen" or "vn.actor.scribe" or "vn.actor.pilot" or "vn.actor.keeper"))
            return (slot, ActorDisplayScale);

        // The panel masks the bottom 40 rows of full-length sprites. Edric is already cropped.
        const int scale = 3;
        const int width = 112 * scale;
        var x = (slot.Center.X - width / 2 + 1) / scale * scale;
        return (new Rectangle(x, PanelY - 104 * scale, width, 144 * scale), scale);
    }

    private bool DrawStageActor(string? key, Rectangle bounds, int scale, bool flipHorizontally) =>
        key is AssetCatalog.FloraHero or "unit.flora.thorn-guard" or "unit.human.militia"
            ? _assets.TryDrawCropped(_canvas, key, bounds, flipHorizontally)
            : !string.IsNullOrWhiteSpace(key) &&
              _assets.TryDrawIntegerScaled(_canvas, key, bounds, scale, flipHorizontally);

    private static Rectangle ActorBounds(int index, int count)
    {
        if (count is >= 1 and <= 3)
        {
            var slotX = count switch
            {
                1 => 528,
                2 => index == 0 ? 320 : 736,
                _ => index switch { 0 => 160, 1 => 528, _ => 896 }
            };
            return new Rectangle(slotX, ActorBaseline - ActorDisplayHeight, ActorDisplayWidth, ActorDisplayHeight);
        }

        return LegacyActorBounds(index, count);
    }

    internal static bool ShouldFlipStageActor(int actorIndex,
        IReadOnlyList<DialogueParticipant> participants, string speakerId)
    {
        if (actorIndex < 0 || actorIndex >= participants.Count || participants.Count < 2)
            return false;

        var speakerIndex = -1;
        var edricIndex = -1;
        for (var index = 0; index < participants.Count; index++)
        {
            if (participants[index].Id == speakerId) speakerIndex = index;
            if (participants[index].Id == "edric") edricIndex = index;
        }
        if (speakerIndex < 0) return false;

        var targetIndex = actorIndex == speakerIndex
            ? (participants[actorIndex].Id != "edric" && edricIndex >= 0
                ? edricIndex
                : FindNearestActor(actorIndex, participants.Count))
            : speakerIndex;
        if (targetIndex < 0 || targetIndex == actorIndex) return false;

        var actorBounds = StagePlacement(actorIndex, participants.Count,
            participants[actorIndex].ActorSpriteKey).Bounds;
        var targetBounds = StagePlacement(targetIndex, participants.Count,
            participants[targetIndex].ActorSpriteKey).Bounds;
        return targetBounds.Center.X < actorBounds.Center.X;
    }

    internal static bool ShouldFlipSpeakerAvatar(int speakerIndex,
        IReadOnlyList<DialogueParticipant> participants, string speakerId) =>
        participants.Any(participant => !string.IsNullOrWhiteSpace(participant.ActorSpriteKey)) &&
        ShouldFlipStageActor(speakerIndex, participants, speakerId);

    private static int FindNearestActor(int actorIndex, int count) =>
        count < 2 ? -1 : actorIndex == 0 ? 1 : actorIndex - 1;

    private static Rectangle LegacyActorBounds(int index, int count)
    {
        const int areaX = 30;
        const int areaY = 76;
        const int areaWidth = 1220;
        const int areaHeight = 338;
        var columns = count switch { <= 1 => 1, <= 3 => count, 4 => 2, _ => 3 };
        var rows = (int)Math.Ceiling(count / (double)columns);
        var cellWidth = areaWidth / columns;
        var cellHeight = areaHeight / rows;
        var width = Math.Min(columns == 1 ? 300 : columns == 2 ? 280 : 250, cellWidth - 20);
        var height = Math.Min(320, cellHeight - 8);
        var column = index % columns;
        var row = index / columns;
        var x = areaX + column * cellWidth + (cellWidth - width) / 2;
        var y = areaY + row * cellHeight + (cellHeight - height) / 2;
        return new Rectangle(x, y, width, height);
    }

    private void DrawDialoguePanel()
    {
        _canvas.Rect(22, PanelY, 1236, PanelHeight, Wood);
        _canvas.Frame(22, PanelY, 1236, PanelHeight, Bronze, 4);
        _canvas.Rect(31, PanelY + 9, 1218, PanelHeight - 18, Parchment);
        _canvas.Frame(31, PanelY + 9, 1218, PanelHeight - 18, new Color(85, 61, 33), 2);

        var speaker = _playback.Dialogue.GetParticipant(
            _playback.Dialogue.Lines[Math.Min(_playback.LineIndex, _playback.Dialogue.Lines.Count - 1)].SpeakerId);
        var speakerIndex = -1;
        for (var index = 0; index < _foreground.Count; index++)
            if (_foreground[index].Id == speaker?.Id)
            {
                speakerIndex = index;
                break;
            }
        var flipAvatar = speakerIndex >= 0 && ShouldFlipSpeakerAvatar(speakerIndex,
            _foreground, speaker!.Id);
        DrawSpeakerPortrait(speaker, flipAvatar);

        _canvas.Rect(217, 451, 2, 224, Bronze);
        if (_playback.ChoicesVisible)
            DrawChoices();
        else
            DrawCurrentLine(speaker);
    }

    private void DrawSpeakerPortrait(DialogueParticipant? speaker, bool flipHorizontally)
    {
        var avatar = new Rectangle(48, 449, 154, 195);
        _canvas.Rect(avatar.X, avatar.Y, avatar.Width, avatar.Height, new Color(60, 45, 31));
        _canvas.Frame(avatar.X, avatar.Y, avatar.Width, avatar.Height, Bronze, 2);
        if (speaker is not null)
        {
            var portraitBounds = new Rectangle(62, 462, 128, 128);
            if (!string.IsNullOrWhiteSpace(speaker.AvatarKey))
            {
                var drewAvatar = _assets.TryDrawIntegerScaled(_canvas, speaker.AvatarKey, portraitBounds,
                    ActorDisplayScale, flipHorizontally);
                if (drewAvatar)
                {
                    _canvas.Frame(portraitBounds.X - 2, portraitBounds.Y - 2, 132, 132, Bronze, 2);
                }
                if (!drewAvatar && !_assets.HasAsset(speaker.AvatarKey) &&
                    !string.IsNullOrWhiteSpace(speaker.PortraitKey))
                    _assets.TryDrawCropped(_canvas, speaker.PortraitKey,
                        new Rectangle(avatar.X + 7, avatar.Y + 7, avatar.Width - 14, avatar.Height - 34),
                        flipHorizontally);
            }
            else if (!string.IsNullOrWhiteSpace(speaker.PortraitKey))
                _assets.TryDrawCropped(_canvas, speaker.PortraitKey,
                    new Rectangle(avatar.X + 7, avatar.Y + 7, avatar.Width - 14, avatar.Height - 34),
                    flipHorizontally);
            var name = speaker.Name.ToUpperInvariant();
            var nameX = avatar.X + (avatar.Width - name.Length * 6) / 2;
            _font.Draw(name, Math.Max(avatar.X + 3, nameX), avatar.Bottom - 23, Gold, 1);
        }
    }

    private void DrawCurrentLine(DialogueParticipant? speaker)
    {
        var title = speaker?.Name.ToUpperInvariant() ?? "РАССКАЗЧИК";
        _font.Draw(title, 238, 454, new Color(104, 73, 36), 2);
        var line = _playback.CurrentLine;
        if (line is not null)
        {
            var wrappedLines = WrapText(line.Text, DialogueColumns);
            var pageCount = Math.Max(1, (wrappedLines.Count + MaxDialogueLinesPerPage - 1) /
                MaxDialogueLinesPerPage);
            var firstLine = _dialoguePageIndex * MaxDialogueLinesPerPage;
            foreach (var (text, index) in wrappedLines.Skip(firstLine).Take(MaxDialogueLinesPerPage)
                         .Select((text, index) => (text, index)))
                _font.Draw(text, 238, 489 + index * 20, Ink, 2);

            var continuation = _dialoguePageIndex + 1 < pageCount ? "СТРАНИЦА" : "ДАЛЕЕ";
            var hint = $"РЕПЛИКА {_playback.LineIndex + 1}/{_playback.Dialogue.Lines.Count}  " +
                       $"СТР. {_dialoguePageIndex + 1}/{pageCount}  КЛИК ИЛИ ENTER - {continuation}";
            _font.Draw(hint, 238, 675, new Color(82, 62, 38), 1);
        }
        _canvas.Rect(ContinueBounds.X, ContinueBounds.Y, ContinueBounds.Width, ContinueBounds.Height,
            new Color(74, 56, 35));
        _canvas.Frame(ContinueBounds.X, ContinueBounds.Y, ContinueBounds.Width, ContinueBounds.Height, Bronze, 2);
        var hasMorePages = _playback.CurrentLine is { } currentLine &&
            WrapText(currentLine.Text, DialogueColumns).Count > (_dialoguePageIndex + 1) * MaxDialogueLinesPerPage;
        _font.Draw(hasMorePages ? "> СТР." : "> ДАЛЕЕ", ContinueBounds.X + 7, ContinueBounds.Y + 9, Gold, 1);
    }

    private void DrawChoices()
    {
        _font.Draw("ВЫБЕРИТЕ, ЧТО ДЕЛАТЬ", 238, 454, new Color(104, 73, 36), 2);
        foreach (var choice in GetVisibleChoices())
        {
            var selected = choice.Index == _selectedChoiceIndex;
            var fill = selected ? new Color(132, 119, 72) : new Color(185, 165, 124);
            _canvas.Rect(choice.Bounds.X, choice.Bounds.Y, choice.Bounds.Width, choice.Bounds.Height,
                new Color(74, 56, 35));
            _canvas.Rect(choice.Bounds.X + 4, choice.Bounds.Y + 4,
                choice.Bounds.Width - 8, choice.Bounds.Height - 8, fill);
            _canvas.Frame(choice.Bounds.X, choice.Bounds.Y, choice.Bounds.Width, choice.Bounds.Height,
                selected ? Gold : Bronze, selected ? 3 : 2);
            _font.Draw((choice.Index + 1) + ".", choice.Bounds.X + 16, choice.Bounds.Y + 12, Ink, 2);
            DrawWrapped(choice.Description, choice.Bounds.X + 62, choice.Bounds.Y + 7,
                ChoiceColumns, 2, Ink, 2);
        }
        var navigationHint = _choiceLayouts.Length > 1
            ? "1-9 ИЛИ КЛИК - ВЫБРАТЬ   UP/DOWN/КОЛЕСО - ЛИСТАТЬ   ESC - НАЗАД"
            : "ENTER ИЛИ КЛИК - ПРИНЯТЬ   ESC - НАЗАД";
        _font.Draw(navigationHint, 238, 675, new Color(82, 62, 38), 1);
    }

    private IReadOnlyList<VisibleChoice> GetVisibleChoices()
    {
        var result = new List<VisibleChoice>();
        var y = ChoiceViewportTop;
        for (var index = _choiceOffset; index < _choiceLayouts.Length; index++)
        {
            var choice = _choiceLayouts[index];
            if (y + choice.Height > ChoiceViewportBottom) break;
            result.Add(new VisibleChoice(index, choice.Id, choice.Description,
                new Rectangle(ChoiceX, y, ChoiceWidth, choice.Height)));
            y += choice.Height + 7;
        }
        return result;
    }

    private void EnsureSelectionVisible()
    {
        if (_selectedChoiceIndex < _choiceOffset) _choiceOffset = _selectedChoiceIndex;
        while (_choiceOffset < _choiceLayouts.Length - 1 &&
               !GetVisibleChoices().Any(choice => choice.Index == _selectedChoiceIndex))
            _choiceOffset++;
    }

    private void SelectChoice(int index)
    {
        if (_closed || index < 0 || index >= _choiceLayouts.Length ||
            !_playback.TrySelectChoice(_choiceLayouts[index].Id, out _)) return;
        _pending = _choiceLayouts[index].Id;
        if (_playback.ChoicesVisible) FinishChoice();
    }

    private void FinishChoice()
    {
        _closed = true;
        _choose(_pending!);
    }

    private void DrawWrapped(string text, int x, int y, int columns, int scale, Color color,
        int lineHeight)
    {
        var lines = WrapText(text, columns);
        for (var index = 0; index < lines.Count; index++)
            _font.Draw(lines[index], x, y + index * 10 * lineHeight, color, scale);
    }

    private void AdvanceDialogue()
    {
        if (_playback.CurrentLine is not { } line) return;
        var lineCount = WrapText(line.Text, DialogueColumns).Count;
        var pageCount = Math.Max(1, (lineCount + MaxDialogueLinesPerPage - 1) /
            MaxDialogueLinesPerPage);
        if (_dialoguePageIndex + 1 < pageCount)
        {
            _dialoguePageIndex++;
            return;
        }
        _dialoguePageIndex = 0;
        _playback.Advance();
        if (_pending != null && _playback.ChoicesVisible) FinishChoice();
    }

    internal static IReadOnlyList<string> WrapText(string text, int columns)
        => CampaignTextLayout.Wrap(text, columns);

    private bool Clicked(MouseState mouse) => mouse.LeftButton == ButtonState.Pressed &&
        _previousMouse.LeftButton == ButtonState.Released;

    private bool Pressed(KeyboardState current, Keys key) =>
        current.IsKeyDown(key) && !_previousKeyboard.IsKeyDown(key);

    private void RememberInput(MouseState mouse, KeyboardState keyboard)
    {
        _previousMouse = mouse;
        _previousKeyboard = keyboard;
    }

    private sealed record ChoiceLayout(int Index, string Id, string Description, int Height);
    private sealed record VisibleChoice(int Index, string Id, string Description, Rectangle Bounds);
}
