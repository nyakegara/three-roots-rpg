using Game.Core.Campaigns;
using Game.MonoGame.Rendering;
using Microsoft.Xna.Framework;

namespace Game.MonoGame.Screens;

internal sealed class CampaignEndingRenderer(PixelCanvas canvas, AssetCatalog assets, PixelFont font,
    string mapId, Campaign? campaign)
{
    private static readonly Color Bronze = new(141, 107, 59);

    internal static readonly Rectangle MenuButton = new(970, 655, 286, 48);

    public void DrawMenuButton()
    {
        var r = MenuButton;
        canvas.Rect(r.X, r.Y, r.Width, r.Height, new Color(40, 30, 25));
        canvas.Frame(r.X, r.Y, r.Width, r.Height, Color.Tan, 2);
        font.Draw("В ГЛАВНОЕ МЕНЮ  ENTER", r.X + 16, r.Y + 17, Color.Wheat, 2);
    }

    public void Draw(int page, bool showResults)
    {
        if (mapId == "flora-01" && campaign?.IsVictory == true)
        {
            DrawIslandVictory(campaign.SelectedChoiceIds.GetValueOrDefault("pasture-choice") == "help");
            return;
        }
        if (mapId == "human-01" && campaign?.IsVictory == true)
        {
            var choices = campaign.SelectedChoiceIds;
            var archive = choices.GetValueOrDefault("old-customs") == "raise-watch";
            assets.TryDraw(canvas, archive ? AssetCatalog.HumanCitadelScene : AssetCatalog.HumanBellHouseScene, new Rectangle(0, 0, 1280, 720));
            canvas.Rect(0, 0, 1280, 720, Color.Black * .35f);
            canvas.Rect(70, 235, 1140, 440, new Color(31, 24, 21) * .94f);
            canvas.Frame(70, 235, 1140, 440, Bronze, 3);
            var paper = new Color(232, 214, 174);
            font.Draw("ГЛАВА II     /     НА СЛЕДУЮЩЕЕ УТРО", 115, 267, Color.Wheat, 2);
            font.Draw(archive ? "ИМЕНА ИЗ АРХИВА" : "ДВА ВЗМАХА ФАКЕЛОМ", 115, 308, paper, 3);
            string[] lines = archive ?
                ["Морвен вынесла из цитадели мокрую книгу. До утра они с Эдриком",
                 "сушили листы у печи. Первой зашла женщина, которая ждала сына.",
                 "Морвен нашла его имя среди погибших и придвинула ей стул.",
                 "К полудню у дверей стояла очередь. Эдрик сам читал имена."] :
                ["У некрополя стихло. Эдрик поднял факел и дважды махнул им.",
                 "От берега отошла лодка. Следом ещё одна. На последней плыла",
                 "смотрительница. Даже в лодке она пересчитывала детей.",
                 "Утром Эдрик отнёс приказ коменданту. Кто вычеркнул верхние дворы?"];
            var row = 370;
            foreach (var line in lines)
            {
                font.Draw(line, 115, row, paper, 2);
                row += 30;
            }
            row += 14;
            foreach (var note in new[] {
                choices.GetValueOrDefault("refugee-roll") switch { "leave-copy" => "Семьи сами сверили список дворов.", "take-list" => "Писарь вычеркнул повторные записи.", _ => null },
                choices.GetValueOrDefault("boat-manifest") switch { "leave-copy" => "В Доме колокола лоцман прочёл имена пассажиров.", "sell-rivets" => "Скобы разбитой лодки забрал снабженец.", _ => null },
                choices.GetValueOrDefault("sluice-register") switch { "preserve-marks" => "У свидетелей осталась копия отметок воды.", "salvage-brass" => "На месте латунной шкалы осталась черта на камне.", _ => null }
            })
            {
                if (note is null) continue;
                font.Draw(note, 115, row, Color.Wheat, 2);
                row += 29;
            }
            font.Draw("R — НАЧАТЬ ЗАНОВО", 115, 627, paper, 1);
            return;
        }
        if (mapId == "undead-01" && campaign is not null)
        {
            if (campaign.IsVictory)
            {
                DrawMorwenEpilogue(page, showResults);
                return;
            }
            canvas.Rect(0, 0, 1280, 720, new Color(24, 23, 21));
            canvas.Rect(72, 54, 1136, 612, new Color(37, 34, 30));
            canvas.Frame(72, 54, 1136, 612, Bronze, 3);
            font.Draw("ГЛАВА III     /     АРМИЯ МОРВЕН РАЗБИТА", 118, 83, new Color(225, 203, 151), 2);
            font.Draw(campaign.SelectedChoiceIds.GetValueOrDefault("final-resolution") == "execute"
                ? "ЭДРИК УДЕРЖАЛ ПЕРЕПРАВУ. ПОСЛЕДНЯЯ ЛОДКА УШЛА."
                : "ЛИАРА УДЕРЖАЛА РОЩУ. ДОЛИНА НЕ ПОДЧИНЕНА.", 118, 150, new Color(233, 220, 184), 2);
            font.Draw("Армия Морвен разбита.", 118, 224, new Color(217, 203, 161), 2);
            font.Draw("Ключи от цитадели остались у коменданта.", 118, 264, new Color(217, 203, 161), 2);
            font.Draw("R — НАЧАТЬ ЗАНОВО", 430, 621, new Color(181, 168, 137), 1);
            return;
        }
        const int x = 306;
        const int y = 250;
        const int width = 668;
        const int height = 172;
        canvas.Rect(x, y, width, height, new Color(40, 29, 21));
        canvas.Frame(x, y, width, height, Bronze, 4);
        canvas.Rect(x + 10, y + 10, width - 20, height - 20, new Color(218, 202, 157));
        canvas.Frame(x + 10, y + 10, width - 20, height - 20, new Color(83, 57, 34), 2);
        var victory = campaign?.IsVictory == true;
        var humanCampaign = mapId == "human-01";
        var undeadEnding = humanCampaign && campaign!.SelectedChoiceIds.GetValueOrDefault("old-customs") == "raise-watch";
        var title = humanCampaign
            ? victory ? undeadEnding ? "ОПИСЬ ВЫНЕСЕНА" : "НАБЕГИ ОСТАНОВЛЕНЫ" : "ДОЛИНА ОСТАЛАСЬ БЕЗ ЗАЩИТЫ"
            : victory ? "ОСТРОВ СПАСЁН" : "КАМПАНИЯ ЗАВЕРШЕНА";
        var body = humanCampaign
            ? victory
                ? undeadEnding ? "ВТОРАЯ ОПИСЬ СОХРАНЕНА. НИЖНИЕ ПОСЁЛКИ ОСТАЛИСЬ СУХИМИ."
                    : "НЕКРОПОЛЬ ЗАМОЛЧАЛ. КОМАНДОВАНИЮ ЕЩЁ ОТВЕЧАТЬ ЗА ПРИКАЗ."
                : "ОТРЯД РАЗБИТ. ПРИКАЗ И ИМЕНА НЕ ДОШЛИ ДО ВЫЖИВШИХ."
            : victory ? "ПРЕДВОДИТЕЛЬ ЛЮДЕЙ ПОБЕЖДЁН. ФЛОРА ЗАЩИТИЛА ОСТРОВ."
                : "АРМИЯ ЛИАРЫ ПАЛА. ОСТРОВ ОСТАЛСЯ БЕЗ ЗАЩИТЫ.";
        font.Draw(title, x + 42, y + 35,
            new Color(58, 43, 28), 3);
        font.Draw(body, x + 42, y + 88, new Color(76, 59, 37), 1);
        font.Draw("R — НАЧАТЬ КАМПАНИЮ ЗАНОВО", x + 52, y + 126,
            new Color(76, 59, 37), 1);
    }

    public void DrawIslandVictory(bool helped)
    {
        StoryFrame.Draw(canvas, assets, font, "cut.shore",
            helped ? "Когда корабли ушли, крестьяне с пастбища помогли Лиаре выкопать молодые яблони."
                   : "Когда корабли ушли, Лиара нашла у пустого загона несколько молодых яблонь.",
            "Часть она оставила на острове. Остальные весной высадила в долине.",
            "ОСТРОВ СПАСЁН    /    ГЛАВА II ОТКРЫТА    /    R — СНАЧАЛА");
    }


    internal static string GroveArt(string? decision, string? passage) =>
        decision == "execute" ? "cut.sentence" : passage == "seal-path" ? "cut.exchange" : "cut.refusal";

    private void DrawMorwenEpilogue(int page, bool showResults)
    {
        if (showResults)
        {
            DrawCampaignResults();
            return;
        }

        var choices = campaign!.SelectedChoiceIds;
        var grove = GroveArt(choices.GetValueOrDefault("final-resolution"), choices.GetValueOrDefault("root-vault"));
        var (art, first, second) = page switch
        {
            0 when grove == "cut.sentence" => (grove, "Лиару казнили у западных ворот.",
                "К тому времени, как стемнело, караул уже вели обратно в некрополь."),
            0 when grove == "cut.exchange" => (grove, "— Сначала вынесите раненых. Я хочу видеть, как они пройдут.",
                "Лиара держала створку, пока мимо неё шли те, кому она обещала защиту."),
            0 => (grove, "— Можешь оставить меня здесь. Караул я тебе не отдам.",
                "Пока Морвен слушала Лиару, последний страж скрылся в нижнем ходе."),
            1 => ("cut.boat", campaign.InheritedEdricEnding == "raise-watch"
                ? "— Моё имя пиши первым. Это я отдал ей книгу, — сказал Эдрик."
                : "— Капитан, вы меня с крыши сняли. Помните? Я видел, кого они увели.",
                choices.GetValueOrDefault("name-garden") == "share-copy"
                ? "Вместе с показаниями смотрительница увезла копию описи."
                : "Смотрительница увезла показания. Единственная опись осталась у Морвен."),
            _ => ("cut.rollcall", "Морвен дочитала список мёртвых и перевернула лист.",
                "— Теперь по одному от каждого двора. Называйте имена.")
        };
        StoryFrame.Draw(canvas, assets, font, art, first, second,
            page == 2 ? "ENTER — ИТОГИ ТРЁХ ГЛАВ" : "ENTER — ДАЛЬШЕ");
    }

    private void DrawCampaignResults()
    {
        assets.TryDraw(canvas, "cut.rollcall", new Rectangle(0, 0, 1280, 720));
        canvas.Rect(0, 0, 1280, 720, new Color(14, 12, 19) * .88f);
        font.Draw("ТРИ КОРНЯ     /     СУДЬБЫ ГЕРОЕВ", 60, 32, Color.Wheat, 3);
        string[] portraits = ["portrait.flora", "vn.avatar.edric", "vn.avatar.morwen"];
        for (var page = 0; page < 3; page++)
        {
            var top = 88 + page * 188;
            var (title, lines) = CampaignResults(page);
            canvas.Rect(60, top, 1160, 2, Bronze);
            assets.TryDraw(canvas, portraits[page], new Rectangle(60, top + 24, 128, 128));
            font.Draw(title, 212, top + 16, new Color(237, 199, 128), 2);
            var y = top + 49;
            foreach (var line in lines)
            {
                font.Draw(line, 212, y, new Color(243, 234, 212), 2);
                y += 22;
            }
        }
        font.Draw("ВЛЕВО — К ПЕРЕКЛИЧКЕ     R — СНАЧАЛА", 60, 675, Color.Wheat, 2);
    }

    private (string Title, string[] Lines) CampaignResults(int page)
    {
        var choices = campaign!.SelectedChoiceIds;
        string title;
        string[] lines;
        if (page == 0)
        {
            title = "I    ЛИАРА     /     ЗАЩИТА ОСТРОВА";
            var finale = choices.GetValueOrDefault("final-resolution");
            var trapped = choices.GetValueOrDefault("root-vault") == "seal-path";
            var released = choices.GetValueOrDefault("first-watchman") == "return-sign";
            var copies = choices.GetValueOrDefault("name-garden") == "share-copy";
            var roster = copies
                ? "Эдрик по копии описи назвал при семьях всех, кого потребовала выдать Морвен."
                : "У ворот остались только Морвен, Лиара и караул. Родных за стену не пустили.";
            var seedlings = choices.GetValueOrDefault("seed-cart") switch
            {
                "let-seeds-pass" => "Весной за рекой на первом из спасённых деревьев распустились почки.",
                "take-supplies" => "Воз распродали. Когда садовник вернулся на пристань, саженцы уже засохли.",
                _ => "У колокольни так и осталась телега с засохшими саженцами."
            };
            lines = finale == "execute"
                ? ["По приказу Морвен Лиару казнили. Караул у западных ворот успел окружить беглецов.",
                    trapped ? "Смотрительница вывела часть людей. Остальных Эдрик потом искал поимённо."
                            : "К тому часу детей и раненых уже вывели через нижний ход.",
                    campaign.CompletedEncounterIds.Contains("edric-stand")
                        ? "Раненого Эдрика унесли на последнюю лодку. Переправа осталась за Морвен."
                        : "Пленных по двое отвели в некрополь.", seedlings]
                : trapped
                    ? [roster, "Стражи просили Лиару передумать. Она молча показала на носилки.",
                        "Детей и раненых выпустили. Морвен забрала караул. Лиару оставили под стражей.", seedlings]
                    : [roster, "Лиара отказалась. Дети и раненые были уже далеко.",
                        released ? "Старый страж вернулся за товарищами и провёл их через нижний ход."
                                 : "Пока шёл разговор, старый страж увёл караул через нижний ход.",
                        "Когда Морвен послала за беглецами, в роще осталась одна Лиара. Её взяли в плен.", seedlings];
        }
        else if (page == 1)
        {
            title = "II    ЭДРИК     /     ГРАНИЦА РАССВЕТА";
            var edric = campaign.InheritedEdricEnding == "raise-watch"
                ? "Эдрик признался семьям, что сам помог Морвен достать книгу из архива."
                : "Люди узнали капитана, который вывел их из низины, и сами дали показания.";
            var proof = choices.GetValueOrDefault("name-garden") == "share-copy"
                ? "Смотрительница зашила опись и показания в подкладку плаща."
                : "Смотрительница увезла показания. Опись осталась у Морвен.";
            var scribe = choices.GetValueOrDefault("scribe-ledger") switch
            {
                "tell-families" => "Писарь прочёл черновик вслух. Судить его пришли семьи из верхних дворов.",
                "sell-silence" => "Писарь заплатил Морвен. В таможне остался только чистовой список.",
                _ => "Эдрик так и не узнал, кто вычеркнул из списка верхние дворы."
            };
            var ferryman = choices.GetValueOrDefault("ferryman") switch
            {
                "release-ferryman" => "Кормчий вернулся домой. Первой на берег выбежала его дочь.",
                "keep-ferryman" => "По ночам кормчий по-прежнему перевозит отряды Морвен.",
                _ => "В Доме колокола кормчего всё ещё числят пропавшим."
            };
            lines = [edric, proof, scribe, ferryman];
        }
        else
        {
            title = "III    МОРВЕН     /     САД БЕЗ РАССВЕТА";
            var watch = choices.GetValueOrDefault("last-refrain") == "lay-to-rest"
                ? "Колокол ударил один раз. Мать похоронила сына в том самом плаще с синей лентой."
                : "Колокол ударил дважды. Наутро мать увидела сына в строю. Он прошёл мимо.";
            var firstWatchman = choices.GetValueOrDefault("first-watchman") switch
            {
                "return-sign" => "У двери в усыпальницу больше никто не стоял. Старый страж унёс свой знак с собой.",
                "destroy-record" => "От записи об увольнении остался пепел. У двери Морвен теперь дежурили две веталы.",
                _ => "На поясе Морвен среди ключей от цитадели по-прежнему висел старый знак увольнения."
            };
            lines = [watch, firstWatchman, "У ворот цитадели Морвен прочла имена мёртвых. На каждое ответили из строя.",
                "Комендант отдал ей ключи от цитадели. Вода в низине больше не поднималась.",
                "К вечеру у ворот выстроились живые. По одному от каждого двора."];
        }
        if (page == 0) lines = ["Лиара отстояла остров и успела высадить в долине первые ростки до потопа.", .. lines];
        return (title, lines);
    }

}
