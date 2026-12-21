using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Game.MonoGame;

/// <summary>Integer raster primitives keep the preview crisp without content assets.</summary>
internal sealed class PixelCanvas : IDisposable
{
    private readonly Texture2D _pixel;
    private readonly SpriteBatch _batch;
    private readonly GraphicsDevice _device;
    private Color _tint = Color.White;

    public PixelCanvas(GraphicsDevice device, SpriteBatch batch)
    {
        _device = device;
        _batch = batch;
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
    }

    private readonly RasterizerState _raster = new() { ScissorTestEnable = true };
    private Point _origin;
    private Rectangle _bounds;
    private float _scale;
    public float UiScale { get; private set; } = 1;

    public void SetDisplay(int width, int height)
    {
        UiScale = Math.Min(width / 1280f, height / 720f);
        var w = (int)MathF.Round(1280 * UiScale);
        var h = (int)MathF.Round(720 * UiScale);
        _bounds = new Rectangle((width - w) / 2, (height - h) / 2, w, h);
        _origin = _bounds.Location;
    }

    public Microsoft.Xna.Framework.Input.MouseState ToUi(Microsoft.Xna.Framework.Input.MouseState mouse) =>
        new((int)MathF.Floor((mouse.X - _origin.X) / UiScale),
            (int)MathF.Floor((mouse.Y - _origin.Y) / UiScale), mouse.ScrollWheelValue,
            mouse.LeftButton, mouse.MiddleButton, mouse.RightButton, mouse.XButton1, mouse.XButton2);

    private bool _smooth;

    public void BeginLayer(float scale, bool smooth = false)
    {
        _scale = scale;
        _smooth = smooth;
        _device.ScissorRectangle = _bounds;
        _batch.Begin(samplerState: smooth ? SamplerState.LinearClamp : SamplerState.PointClamp, blendState: BlendState.AlphaBlend,
            rasterizerState: _raster, transformMatrix: Matrix.CreateScale(scale, scale, 1) *
                Matrix.CreateTranslation(_origin.X, _origin.Y, 0));
    }

    public void SwitchLayer(float scale, bool smooth = false)
    {
        if (_scale == scale && _smooth == smooth) return;
        var clip = _device.ScissorRectangle;
        _batch.End();
        BeginLayer(scale, smooth);
        _device.ScissorRectangle = clip;
    }

    public IDisposable PushClip(Rectangle rectangle)
    {
        var previous = _device.ScissorRectangle;
        var clip = new Rectangle(_origin.X + (int)(rectangle.X * _scale), _origin.Y + (int)(rectangle.Y * _scale),
            (int)MathF.Ceiling(rectangle.Width * _scale), (int)MathF.Ceiling(rectangle.Height * _scale));
        _device.ScissorRectangle = Rectangle.Intersect(previous, clip);
        return new ClipScope(_device, previous);
    }

    public IDisposable SoftenNight(float amount)
    {
        var previous = _tint;
        _tint = Color.Lerp(previous, Color.White, amount);
        return new TintScope(this, previous);
    }

    public IDisposable PushTint(Color tint)
    {
        var previous = _tint;
        _tint = BattleLighting.TintPreservingAlpha(_tint, tint);
        return new TintScope(this, previous);
    }

    public void Rect(int x, int y, int width, int height, Color color)
    {
        if (width > 0 && height > 0)
            _batch.Draw(_pixel, new Rectangle(x, y, width, height), Tint(color));
    }

    public void Texture(Texture2D texture, Rectangle destination, float opacity = 1f)
    {
        opacity = float.IsFinite(opacity) ? Math.Clamp(opacity, 0f, 1f) : 0f;
        _batch.Draw(texture, destination, Tint(Color.White * opacity));
    }

    public void Texture(Texture2D texture, Rectangle source, Rectangle destination) =>
        _batch.Draw(texture, destination, source, Tint(Color.White));

    public void Texture(Texture2D texture, Rectangle source, Rectangle destination, bool flipHorizontally) =>
        _batch.Draw(texture, destination, source, Tint(Color.White), 0f, Vector2.Zero,
            flipHorizontally ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);

    private Color Tint(Color color) => BattleLighting.TintPreservingAlpha(color, _tint);

    public void Frame(int x, int y, int width, int height, Color color, int thickness = 2)
    {
        Rect(x, y, width, thickness, color);
        Rect(x, y + height - thickness, width, thickness, color);
        Rect(x, y, thickness, height, color);
        Rect(x + width - thickness, y, thickness, height, color);
    }

    public void Line(Vector2 from, Vector2 to, Color color, int thickness = 1)
    {
        var x = (int)MathF.Round(from.X);
        var y = (int)MathF.Round(from.Y);
        var endX = (int)MathF.Round(to.X);
        var endY = (int)MathF.Round(to.Y);
        var dx = Math.Abs(endX - x);
        var dy = -Math.Abs(endY - y);
        var sx = x < endX ? 1 : -1;
        var sy = y < endY ? 1 : -1;
        var error = dx + dy;
        while (true)
        {
            Rect(x - thickness / 2, y - thickness / 2, thickness, thickness, color);
            if (x == endX && y == endY)
                break;
            var doubled = error * 2;
            if (doubled >= dy) { error += dy; x += sx; }
            if (doubled <= dx) { error += dx; y += sy; }
        }
    }

    public void Polygon(IReadOnlyList<Vector2> vertices, Color color)
    {
        var minY = (int)MathF.Ceiling(vertices.Min(p => p.Y));
        var maxY = (int)MathF.Floor(vertices.Max(p => p.Y));
        for (var y = minY; y <= maxY; y++)
        {
            var left = float.MaxValue;
            var right = float.MinValue;
            for (var i = 0; i < vertices.Count; i++)
            {
                var a = vertices[i];
                var b = vertices[(i + 1) % vertices.Count];
                if ((a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y))
                {
                    var x = a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    left = MathF.Min(left, x);
                    right = MathF.Max(right, x);
                }
            }

            if (left <= right)
                Rect((int)MathF.Ceiling(left), y,
                    (int)MathF.Floor(right) - (int)MathF.Ceiling(left) + 1, 1, color);
        }
    }

    public void Outline(IReadOnlyList<Vector2> vertices, Color color, int thickness = 2)
    {
        for (var i = 0; i < vertices.Count; i++)
            Line(vertices[i], vertices[(i + 1) % vertices.Count], color, thickness);
    }

    public void Dispose()
    {
        _raster.Dispose();
        _pixel.Dispose();
    }

    private sealed class ClipScope(GraphicsDevice device, Rectangle previous) : IDisposable
    {
        public void Dispose() => device.ScissorRectangle = previous;
    }

    private sealed class TintScope(PixelCanvas canvas, Color previous) : IDisposable
    {
        public void Dispose() => canvas._tint = previous;
    }
}
