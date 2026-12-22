using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Game.MonoGame.Rendering;

namespace Game.MonoGame;

/// <summary>
/// Optional, cached art overrides. Keys are filenames under the executable's Content/art
/// directory; absent files retain the procedural preview art. No working-directory dependency.
/// </summary>
internal sealed class AssetCatalog : IDisposable
{
    public const string FloraHero = "hero.flora";
    public const string HumanHero = "hero.human";
    public const string UndeadHero = "hero.undead";
    public const string HumanGuard = "unit.human.guard";
    public const string Rock = "terrain.rock";
    public const string FloraPortrait = "portrait.flora";
    public const string HumanPortrait = "portrait.human";
    public const string UndeadPortrait = "portrait.undead";
    public const string HumanCommanderPortrait = "portrait.human.commander";
    public const string HumanCaretakerPortrait = "portrait.human.caretaker";
    public const string HumanScribePortrait = "portrait.human.scribe";
    public const string HumanPilotPortrait = "portrait.human.pilot";
    public const string HumanKeeperPortrait = "portrait.human.keeper";
    public const string HumanCitadelScene = "scene.human.citadel";
    public const string HumanBellHouseScene = "scene.human.bell-house";
    public const string HumanOldCustomsScene = "scene.human.old-customs";
    public const string HumanDamApproachScene = "scene.human.dam-approach";
    public const string HumanRefugeeRollScene = "scene.human.refugee-roll";
    public const string HumanBoatManifestScene = "scene.human.boat-manifest";
    public const string HumanSluiceRegisterScene = "scene.human.sluice-register";
    public const string UndeadNameGardenScene = "scene.undead.name-garden";
    public const string CryptMap = "exploration.undead-crypt";
    public const string UndeadCryptScene = "scene.undead.crypt";
    public const string UndeadGroveScene = "scene.undead.grove";
    public const string UndeadPierScene = "scene.undead.pier";
    public const string AncientOak = "terrain.old-oak";
    public const string ForestTree = "terrain.forest-tree";
    public const string Treasure = "poi.treasure";
    public const string AdventureGround = "exploration.ground";
    public const string FloraIslandGround = "exploration.flora-island";
    public const string Necropolis = "exploration.undead-necropolis";
    public const string HumanBorderGround = "exploration.human-border";
    public const string HumanBorderDamEdit = "exploration.human-border-dam-edit-v3";
    public const string FloraIslandNorthWest = "exploration.flora-island-v5-nw";
    public const string FloraIslandNorthEast = "exploration.flora-island-v5-ne";
    public const string FloraIslandSouthWest = "exploration.flora-island-v5-sw";
    public const string FloraIslandSouthEast = "exploration.flora-island-v5-se";
    public const string RootGreenhouse = "poi.flora.root-greenhouse";
    public const string SunnyClearing = "poi.flora.sunny-clearing";
    public const string SporeCircle = "poi.flora.spore-circle";
    public const string HumanBellHouse = "poi.human.bell-house";
    public const string HumanOldCustoms = "poi.human.old-customs";
    public const string HumanOrderBarracks = "poi.human.order-barracks";
    public const string UndeadBurialYard = "poi.undead.burial-yard";
    public const string BattlefieldForestDay = "battlefield.forest.day";
    public const string BattlefieldForestNight = "battlefield.forest.night";
    private readonly Dictionary<string, TextureAsset> _textures = new();
    private readonly Dictionary<string, Texture2D> _idleTextures = new();
    private readonly Dictionary<string, int> _idleTopPadding = new();
    private readonly Dictionary<string, Texture2D> _actionTextures = new();
    private readonly Dictionary<string, Rectangle[]> _actionFrameBounds = new();
    private readonly Dictionary<string, byte[]> _hitAlpha = new();
    private readonly Dictionary<string, Texture2D> _heroWalkTextures = new();

    public static string HeroKey(string heroId) => heroId switch
    {
        "edric" or "human" => HumanHero,
        "morven" or "undead" => UndeadHero,
        _ => FloraHero
    };

    public static string PortraitKey(string heroId) => heroId switch
    {
        "edric" or "human" => HumanPortrait,
        "morven" or "undead" => UndeadPortrait,
        _ => FloraPortrait
    };

    public AssetCatalog(GraphicsDevice device, int mapPixelSize = 0, string mapDetailStyle = "original")
    {
        _mapDetailStyle = mapDetailStyle;
        _mapPixelSize = mapPixelSize;
        LoadTextures(device);
        LoadIdleSprites(device);
        LoadActionSprites(device);
        LoadHeroWalks(device);
    }

    private readonly string _mapDetailStyle;
    private readonly int _mapPixelSize;

    private void LoadTextures(GraphicsDevice device)
    {
        foreach (var key in new[] { FloraHero, HumanHero, UndeadHero, HumanGuard, Rock,
                     FloraPortrait, HumanPortrait, UndeadPortrait,
                     HumanCommanderPortrait, HumanCaretakerPortrait, HumanScribePortrait,
                     HumanPilotPortrait, HumanKeeperPortrait,
                     HumanCitadelScene, HumanBellHouseScene, HumanOldCustomsScene,
                     HumanDamApproachScene, HumanRefugeeRollScene, HumanBoatManifestScene,
                     HumanSluiceRegisterScene, UndeadNameGardenScene, UndeadCryptScene, CryptMap,
                     UndeadGroveScene, UndeadPierScene,
                     "vn.scene.human.citadel", "vn.scene.human.bell-house", "vn.scene.human.old-customs",
                     "vn.scene.human.dam-approach", "vn.scene.human.refugee-roll",
                     "vn.scene.human.boat-manifest", "vn.scene.human.sluice-register",
                     "vn.actor.edric", "vn.actor.morwen", "vn.actor.commander", "vn.actor.caretaker",
                     "cut.siege", "cut.sentence", "cut.exchange", "cut.refusal", "cut.boat", "cut.rollcall",
                     "battle.prop.rock", "battle.prop.log", "battle.prop.shrub",
                     "menu.silhouette.0", "menu.silhouette.1", "menu.silhouette.2",
                     "menu.0", "menu.1", "menu.2", "menu.card.0", "menu.card.1", "menu.card.2",
                     "cut.landing", "cut.shore", "cut.bell", "cut.customs",
                     "cut.spring", "cut.shard", "cut.keys", "cut.voices",
                     "vn.actor.choir", "vn.avatar.choir",
                     "vn.actor.mother", "vn.actor.watchman", "vn.actor.ferryman", "vn.actor.gardener",
                     "vn.avatar.mother", "vn.avatar.watchman", "vn.avatar.ferryman", "vn.avatar.gardener",
                     "vn.actor.scribe", "vn.actor.pilot", "vn.actor.pilot.stage", "vn.actor.keeper",
                     "vn.avatar.edric", "vn.avatar.morwen", "vn.avatar.commander", "vn.avatar.caretaker",
                     "vn.avatar.scribe", "vn.avatar.pilot", "vn.avatar.keeper",
                     AncientOak, ForestTree, Treasure, AdventureGround, FloraIslandGround,
                     "unit.flora.sprout", "unit.flora.thorn-guard", "unit.flora.ember-bloom",
                     "unit.flora.pod-slinger", "unit.flora.root-warden",
                     "unit.human.militia", "unit.human.longbow", "unit.human.banner-knight",
                     "unit.human.order-hunter", "unit.human.inquisitor",
                     "unit.undead.utburd", "unit.undead.silat", "unit.undead.nachzehrer",
                     "unit.undead.vetala", "unit.undead.asura-preta",
                     "unit.human.militia.attack", "unit.human.longbow.attack",
                     "unit.human.banner-knight.attack", "unit.human.order-hunter.attack",
                     "unit.human.inquisitor.attack", "unit.human.inquisitor.cast", "unit.human.longbow.released",
                     RootGreenhouse, SunnyClearing, SporeCircle,
                     "poi.human.camp", "poi.human.cathedral", "poi.undead.hut", "poi.undead.crypt",
                     HumanBellHouse, HumanOldCustoms, HumanOrderBarracks, UndeadBurialYard,
                     BattlefieldForestDay, BattlefieldForestNight,
                     "battlefield.crypt", "battlefield.flood", "battlefield.grove", "battlefield.cemetery",
                     "battlefield.citadel", "battlefield.coast", "battlefield.ridge", "battlefield.ash", "battlefield.pasture" })
        {
            LoadTexture(device, key, 0);
        }
    }

    public void EnsureCampaignGround(GraphicsDevice device, string campaignId)
    {
        string[] keys = campaignId switch
        {
            "human-01" => [HumanBorderGround, HumanBorderDamEdit],
            "undead-01" => [Necropolis],
            "flora-01" => [FloraIslandNorthWest, FloraIslandNorthEast, FloraIslandSouthWest, FloraIslandSouthEast],
            _ => []
        };
        if (keys.All(HasAsset)) return;
        var diagnostic = campaignId == "flora-01" && (_mapPixelSize > 0 || _mapDetailStyle != "original");
        foreach (var key in keys)
            if (!HasAsset(key)) LoadTexture(device, key, _mapPixelSize, prepareGround: !diagnostic);
        if (campaignId == "flora-01" && _mapDetailStyle != "original") ApplyIslandDetail(_mapDetailStyle);
    }

    private void LoadTexture(GraphicsDevice device, string key, int mapPixelSize, bool prepareGround = false)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Content", "art", key + ".png");
        if (!File.Exists(path))
            return;

        try
        {
            using var stream = File.OpenRead(path);
            var texture = LoadPremultiplied(device, stream, out var contentBounds);
            if (key == HumanBorderDamEdit)
                HumanBorderArt.ApplyDamEditMask(texture);
            if (prepareGround)
            {
                using var original = texture;
                var pixels = new Color[original.Width * original.Height];
                original.GetData(pixels);
                var filtered = MapDetailFilter.PrepareGround(pixels, original.Width, original.Height);
                texture = new Texture2D(device, original.Width / 2, original.Height / 2);
                texture.SetData(filtered);
                contentBounds = texture.Bounds;
            }
            if (mapPixelSize > 0 && key is FloraIslandNorthWest or FloraIslandNorthEast or
                FloraIslandSouthWest or FloraIslandSouthEast)
            {
                var pixels = new Color[texture.Width * texture.Height];
                texture.GetData(pixels);
                var east = key is FloraIslandNorthEast or FloraIslandSouthEast;
                var south = key is FloraIslandSouthWest or FloraIslandSouthEast;
                MapPixelFilter.Apply(pixels, texture.Width, texture.Height, mapPixelSize,
                    east ? texture.Width : 0, south ? texture.Height : 0);
                texture.SetData(pixels);
            }
            _textures.Add(key, new TextureAsset(texture, contentBounds));
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // An unreadable override should not prevent opening the debug map.
            System.Diagnostics.Trace.TraceWarning("Cannot load art '{0}': {1}", path, exception.Message);
        }
    }

    private void ApplyIslandDetail(string mapDetailStyle)
    {
        var keys = new[] { FloraIslandNorthWest, FloraIslandNorthEast,
            FloraIslandSouthWest, FloraIslandSouthEast };
        if (keys.All(_textures.ContainsKey))
        {
            var textures = keys.Select(key => _textures[key].Texture).ToArray();
            var width = textures[0].Width;
            var height = textures[0].Height;
            if (textures.All(texture => texture.Width == width && texture.Height == height))
            {
                var tiles = textures.Select(texture => {
                    var data = new Color[width * height];
                    texture.GetData(data);
                    return data;
                }).ToArray();
                // Filter the assembled island so internal joins use their actual neighbours.
                MapDetailFilter.ApplyTiles(tiles, width, height, mapDetailStyle);
                for (var index = 0; index < textures.Length; index++) textures[index].SetData(tiles[index]);
            }
        }
    }

    private static string AnimationPath(string key)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Content", "art", "animations", key + ".png");
        var revised = Path.ChangeExtension(path, "v2.png");
        return File.Exists(revised) ? revised : path;
    }

    private void LoadIdleSprites(GraphicsDevice device)
    {
        foreach (var key in new[] { "unit.flora.thorn-guard.idle", "unit.human.militia.idle",
                     "unit.human.banner-knight.idle", "unit.human.inquisitor.idle" })
        {
            var path = AnimationPath(key);
            if (!File.Exists(path)) continue;
            try
            {
                using var stream = File.OpenRead(path);
                var texture = LoadPremultiplied(device, stream, out var visible);
                if (texture.Width == 256 && texture.Height == 80)
                {
                    _idleTextures.Add(key, texture);
                    _idleTopPadding.Add(key, visible.Top);
                }
                else texture.Dispose();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                System.Diagnostics.Trace.TraceWarning("Cannot load idle art '{0}': {1}", path, exception.Message);
            }
        }
    }

    private void LoadActionSprites(GraphicsDevice device)
    {
        foreach (var key in new[] { "unit.flora.sprout.actions", "unit.flora.thorn-guard.actions",
                     "unit.flora.ember-bloom.actions", "unit.flora.pod-slinger.actions",
                     "unit.flora.root-warden.actions", "unit.human.militia.actions", "unit.human.longbow.actions",
                     "unit.human.banner-knight.actions", "unit.human.order-hunter.actions",
                     "unit.human.inquisitor.actions", "unit.undead.utburd.actions",
                     "unit.undead.silat.actions", "unit.undead.nachzehrer.actions",
                     "unit.undead.vetala.actions", "unit.undead.asura-preta.actions" })
        {
            var path = AnimationPath(key);
            if (!File.Exists(path)) continue;
            try
            {
                using var stream = File.OpenRead(path);
                var texture = LoadPremultiplied(device, stream, out _);
                var cellWidth = texture.Width / 4;
                var cellHeight = texture.Width == 768 ? 192 : cellWidth * 5 / 4;
                var supported = texture.Width == 512 && texture.Height == 320 ||
                    texture.Width == 256 && texture.Height is 160 or 320 ||
                    texture.Width == 768 && texture.Height is 192 or 384;
                if (supported)
                {
                    var frames = new Rectangle[texture.Height / cellHeight * 4];
                    var pixels = new Color[texture.Width * texture.Height];
                    texture.GetData(pixels);
                    for (var index = 0; index < frames.Length; index++)
                    {
                        var frame = new Rectangle(index % 4 * cellWidth, index / 4 * cellHeight,
                            cellWidth, cellHeight);
                        frames[index] = ActionFrameLayout.FindVisibleBounds(pixels, texture.Width, frame);
                    }
                    _actionTextures.Add(key, texture);
                    _actionFrameBounds.Add(key, frames);
                }
                else texture.Dispose();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                System.Diagnostics.Trace.TraceWarning("Cannot load action art '{0}': {1}", path, exception.Message);
            }
        }
    }

    private void LoadHeroWalks(GraphicsDevice device)
    {
        foreach (var faction in new[] { "flora", "human", "undead" })
        {
            var heroPath = Path.Combine(AppContext.BaseDirectory, "Content", "art", "animations", $"hero.{faction}.walk.png");
            if (!File.Exists(heroPath)) continue;
            try
            {
                using var stream = File.OpenRead(heroPath);
                var texture = LoadPremultiplied(device, stream, out _);
                if (texture.Width == 256 && texture.Height == 720)
                {
                    _heroWalkTextures.Add(faction, texture);
                    _heroWalkTextures.Add(faction + ".outline", HeroOutline(device, texture));
                }
                else texture.Dispose();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                System.Diagnostics.Trace.TraceWarning("Cannot load hero animation: {0}", exception.Message);
            }
        }
    }

    private static Texture2D LoadPremultiplied(GraphicsDevice device, Stream stream, out Rectangle contentBounds)
    {
        // FromStream preserves straight PNG alpha; the shared batch uses AlphaBlend.
        var texture = Texture2D.FromStream(device, stream);
        try
        {
            var pixels = new Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            contentBounds = FindVisibleBounds(pixels, texture.Width, texture.Height);
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = Color.FromNonPremultiplied(pixels[i].R, pixels[i].G, pixels[i].B, pixels[i].A);
            texture.SetData(pixels);
            return texture;
        }
        catch
        {
            texture.Dispose();
            throw;
        }
    }

    public bool HasAsset(string key) => _textures.ContainsKey(key);

    private static Texture2D HeroOutline(GraphicsDevice device, Texture2D sheet)
    {
        var pixels = new Color[sheet.Width * sheet.Height];
        sheet.GetData(pixels);
        var outline = new Color[pixels.Length];
        for (var y = 0; y < sheet.Height; y++)
        for (var x = 0; x < sheet.Width; x++)
        {
            var i = y * sheet.Width + x;
            if (pixels[i].A > 0) continue;
            if ((x % 64 > 0 && pixels[i - 1].A > 128) || (x % 64 < 63 && pixels[i + 1].A > 128) ||
                (y % 80 > 0 && pixels[i - sheet.Width].A > 128) || (y % 80 < 79 && pixels[i + sheet.Width].A > 128))
                outline[i] = new Color(255, 222, 146) * 0.72f;
        }
        var result = new Texture2D(device, sheet.Width, sheet.Height);
        result.SetData(outline);
        return result;
    }

    public bool TryDrawHeroWalk(PixelCanvas canvas, string heroId, Rectangle destination,
        bool moving, System.Numerics.Vector2 direction, float seconds)
    {
        var faction = heroId switch { "edric" => "human", "morven" => "undead", _ => "flora" };
        if (!_heroWalkTextures.TryGetValue(faction, out var texture)) return false;
        var octant = ((int)MathF.Round(MathF.Atan2(direction.Y, direction.X) / (MathF.PI / 4)) + 8) % 8;
        var row = moving ? (octant + 2) % 8 : 8;
        var cardinal = row is 0 or 4;
        var frame = moving ? (int)(seconds / (cardinal ? 0.44f : 0.22f)) % (cardinal ? 2 : 4) : 0;
        var source = new Rectangle(frame * 64, row * 80, 64, 80);
        canvas.Texture(_heroWalkTextures[faction + ".outline"], source, destination);
        canvas.Texture(texture, source, destination);
        return true;
    }

    public bool TryDrawIdle(PixelCanvas canvas, string key, Rectangle destination, int frame, out int visibleTop)
    {
        visibleTop = destination.Top;
        if (!_idleTextures.TryGetValue(key, out var texture)) return false;
        visibleTop += (int)MathF.Round(_idleTopPadding[key] * destination.Height / 80f);
        canvas.Texture(texture, new Rectangle(Math.Abs(frame % 4) * 64, 0, 64, 80), destination);
        return true;
    }

    public bool TryDrawAction(PixelCanvas canvas, string key, Rectangle destination, int frame,
        bool secondary, bool flipHorizontally)
    {
        if (!_actionTextures.TryGetValue(key, out var texture)) return false;
        var wide = texture.Width == 768;
        var index = wide ? new[] { 0, 1, 1, 2, 2, 3, 3, 0 }[Math.Clamp(frame, 0, 7)]
            + (secondary && texture.Height == 384 ? 4 : 0)
            : Math.Clamp(frame, 0, 7) + (secondary && texture.Width == 256 && texture.Height == 320 ? 8 : 0);
        var cellWidth = texture.Width / 4;
        var cellHeight = wide ? 192 : cellWidth * 5 / 4;
        var source = _actionFrameBounds[key][index];
        if (source.IsEmpty)
            source = new Rectangle(index % 4 * cellWidth, index / 4 * cellHeight, cellWidth, cellHeight);
        var reference = _actionFrameBounds[key][0];
        // Keep the approved Asura body scale: its new anticipation raises the
        // sword higher, which must not shrink the entire creature to that box.
        if (key == "unit.undead.asura-preta.actions") reference = new Rectangle(18, 65, 119, 103);
        if (reference.IsEmpty) reference = new Rectangle(0, 0, cellWidth, cellHeight);
        var fitted = ActionFrameLayout.FitToReference(source, reference, destination, flipHorizontally,
            cellWidth, cellHeight);
        canvas.Texture(texture, source, fitted, flipHorizontally);
        return true;
    }

    public Rectangle GetVisibleDestination(string key, Rectangle destination)
    {
        if (!_textures.TryGetValue(key, out var asset)) return destination;
        var source = asset.ContentBounds;
        var xScale = destination.Width / (float)asset.Texture.Width;
        var yScale = destination.Height / (float)asset.Texture.Height;
        return new Rectangle(destination.X + (int)MathF.Round(source.X * xScale),
            destination.Y + (int)MathF.Round(source.Y * yScale),
            (int)MathF.Round(source.Width * xScale), (int)MathF.Round(source.Height * yScale));
    }

    public bool TryDraw(PixelCanvas canvas, string key, Rectangle destination, float opacity = 1f)
    {
        if (!_textures.TryGetValue(key, out var asset))
            return false;

        canvas.Texture(asset.Texture, destination, opacity);
        return true;
    }

    public bool TryDrawIntegerScaled(PixelCanvas canvas, string key, Rectangle destination, int scale = 2,
        bool flipHorizontally = false)
    {
        if (scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        if (!_textures.TryGetValue(key, out var asset) ||
            asset.Texture.Width * scale != destination.Width ||
            asset.Texture.Height * scale != destination.Height ||
            destination.X % scale != 0 || destination.Y % scale != 0)
            return false;

        canvas.Texture(asset.Texture, new Rectangle(0, 0, asset.Texture.Width, asset.Texture.Height), destination,
            flipHorizontally);
        return true;
    }

    public bool TryDrawCropped(PixelCanvas canvas, string key, Rectangle bounds, bool flipHorizontally = false)
    {
        if (!_textures.TryGetValue(key, out var asset))
            return false;

        canvas.Texture(asset.Texture, asset.ContentBounds, GetCroppedDestination(key, bounds), flipHorizontally);
        return true;
    }

    public Rectangle GetCroppedDestination(string key, Rectangle bounds)
    {
        if (!_textures.TryGetValue(key, out var asset)) return bounds;
        var source = asset.ContentBounds;
        var scale = Math.Min(bounds.Width / (float)source.Width, bounds.Height / (float)source.Height);
        var width = Math.Max(1, (int)MathF.Round(source.Width * scale));
        var height = Math.Max(1, (int)MathF.Round(source.Height * scale));
        return new Rectangle(bounds.X + (bounds.Width - width) / 2,
            bounds.Y + (bounds.Height - height) / 2, width, height);
    }

    public bool IsCroppedPixelHit(string key, Rectangle bounds, Point point, bool flip = false)
    {
        if (!_textures.TryGetValue(key, out var asset)) return false;
        var destination = GetCroppedDestination(key, bounds);
        if (!destination.Contains(point)) return false;
        if (!_hitAlpha.TryGetValue(key, out var alpha))
        {
            // Cache only sprites actually hovered; never duplicate the large map textures.
            var pixels = new Color[asset.Texture.Width * asset.Texture.Height];
            asset.Texture.GetData(pixels);
            alpha = pixels.Select(pixel => pixel.A).ToArray();
            _hitAlpha.Add(key, alpha);
        }
        return SpriteHitTest.IsVisible(alpha, asset.Texture.Width, asset.ContentBounds, destination, point, flip);
    }

    private static Rectangle FindVisibleBounds(IReadOnlyList<Color> pixels, int width, int height)
    {
        var minX = width;
        var minY = height;
        var maxX = -1;
        var maxY = -1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (pixels[y * width + x].A < 128) continue;
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        if (maxX < minX || maxY < minY)
            return new Rectangle(0, 0, width, height);

        const int edgePadding = 2;
        minX = Math.Max(0, minX - edgePadding);
        minY = Math.Max(0, minY - edgePadding);
        maxX = Math.Min(width - 1, maxX + edgePadding);
        maxY = Math.Min(height - 1, maxY + edgePadding);
        return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    public void Dispose()
    {
        foreach (var texture in _heroWalkTextures.Values) texture.Dispose();
        _heroWalkTextures.Clear();
        foreach (var asset in _textures.Values)
            asset.Texture.Dispose();
        _textures.Clear();
        foreach (var texture in _idleTextures.Values) texture.Dispose();
        _idleTextures.Clear();
        _idleTopPadding.Clear();
        foreach (var texture in _actionTextures.Values) texture.Dispose();
        _actionTextures.Clear();
        _actionFrameBounds.Clear();
        _hitAlpha.Clear();
    }

    private sealed record TextureAsset(Texture2D Texture, Rectangle ContentBounds);
}
