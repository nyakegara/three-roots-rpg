using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

sealed record Part(int Id, int Area, int Left, int Top, int Right, int Bottom, double Cx, double Cy)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

sealed class Group(Part main, int frame, double pivotX)
{
    public Part Main = main;
    public int Frame = frame;
    public double PivotX = pivotX;
    public int PivotY = main.Bottom;
    public HashSet<int> Ids = [main.Id];
    public int Left = main.Left, Top = main.Top, Right = main.Right, Bottom = main.Bottom;
    public void Add(Part part)
    {
        Ids.Add(part.Id);
        Left = Math.Min(Left, part.Left);
        Top = Math.Min(Top, part.Top);
        Right = Math.Max(Right, part.Right);
        Bottom = Math.Max(Bottom, part.Bottom);
    }
}

internal sealed class SpriteAtlas
{
    public string Path;
    public int Width, Height, Columns, Rows, Stride;
    public int[] Labels;
    public byte[] Bytes;
    public List<Part> Components = [];
    public Dictionary<int, Group> Groups = [];
    public List<object> Attachments = [];
    public double Scale, FitScale;
    public int[] RowGrounds = [];
    public long Transparent, Partial, Opaque;
    public Color Pixel(int x, int y)
    {
        var i = y * Stride + x * 4;
        return Color.FromArgb(Bytes[i + 3], Bytes[i + 2], Bytes[i + 1], Bytes[i]);
    }

    public SpriteAtlas(string path, int columns, int rows, int cutoff, int[] box, int baseline, string anchorMode)
    {
        Path = path;
        Columns = columns;
        Rows = rows;
        using var image = new Bitmap(Path);
        Width = image.Width;
        Height = image.Height;
        var data = image.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Stride = data.Stride;
        Bytes = new byte[Stride * Height];
        try
        {
            Marshal.Copy(data.Scan0, Bytes, 0, Bytes.Length);
        }
        finally
        {
            image.UnlockBits(data);
        }

        Labels = new int[Width * Height];
        FindComponents(cutoff);
        var cellWidth = Width / (double)Columns;
        var cellHeight = Height / (double)Rows;
        var mains = AssignFrames(cellWidth, cellHeight, anchorMode);
        AttachDetails(mains, cellWidth, cellHeight);
        Fit(box, baseline);
        Console.WriteLine($"UNPACK {System.IO.Path.GetFileName(Path)}: primary{mains.Length}/{Columns * Rows}, total{Components.Count}, fixedscale{Scale:F9}");
    }

    private void FindComponents(int cutoff)
    {
        var queue = new int[Width * Height];
        bool Visible(int x, int y) => Bytes[y * Stride + x * 4 + 3] >= cutoff;
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var a = Bytes[y * Stride + x * 4 + 3];
                if (a == 0)
                    Transparent++;
                else if (a == 255)
                    Opaque++;
                else
                    Partial++;
            }

        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var start = y * Width + x;
                if (Labels[start] != 0 || !Visible(x, y))
                    continue;
                var id = Components.Count + 1;
                var head = 0;
                var tail = 1;
                queue[0] = start;
                Labels[start] = id;
                var left = x;
                var right = x;
                var top = y;
                var bottom = y;
                long sx = 0, sy = 0;
                while (head < tail)
                {
                    var index = queue[head++];
                    var px = index % Width;
                    var py = index / Width;
                    sx += px;
                    sy += py;
                    left = Math.Min(left, px);
                    right = Math.Max(right, px);
                    top = Math.Min(top, py);
                    bottom = Math.Max(bottom, py);
                    for (var ny = Math.Max(0, py - 1); ny <= Math.Min(Height - 1, py + 1); ny++)
                        for (var nx = Math.Max(0, px - 1); nx <= Math.Min(Width - 1, px + 1); nx++)
                        {
                            var next = ny * Width + nx;
                            if (Labels[next] == 0 && Visible(nx, ny))
                            {
                                Labels[next] = id;
                                queue[tail++] = next;
                            }
                        }
                }

                Components.Add(new Part(id, tail, left, top, right + 1, bottom + 1, sx / (double)tail, sy / (double)tail));
            }
    }

    private Part[] AssignFrames(double cw, double ch, string anchorMode)
    {
        var mains = Components.Where(c => c.Area >= cw * ch * .1 && c.Height >= ch * .35).ToArray();
        if (mains.Length != Columns * Rows)
            throw new InvalidOperationException($"{Path}: expected{Columns * Rows}primary components, found{mains.Length}; no automatic split/repair performed.");
        foreach (var main in mains)
        {
            var frame = Math.Clamp((int)(main.Cy / ch), 0, Rows - 1) * Columns + Math.Clamp((int)(main.Cx / cw), 0, Columns - 1);
            if (Groups.ContainsKey(frame))
                throw new InvalidOperationException($"{Path}: duplicate primary assignment frame{frame}; no automatic repair.");
            double mass = 0, sum = 0;
            for (var y = main.Bottom - (int)Math.Ceiling(main.Height * .15); y < main.Bottom; y++)
                for (var x = main.Left; x < main.Right; x++)
                    if (Labels[y * Width + x] == main.Id)
                    {
                        mass++;
                        sum += x + .5;
                    }

            Groups.Add(frame, new Group(main, frame, sum / mass));
        }

        RowGrounds = Enumerable.Range(0, Rows).Select(row => Groups.Values.Where(g => g.Frame / Columns == row).Max(g => g.Main.Bottom)).ToArray();
        if (anchorMode == "cell")
        {
            foreach (var group in Groups.Values)
            {
                group.PivotX = (group.Frame % Columns + .5) * cw;
                group.PivotY = RowGrounds[group.Frame / Columns];
            }
        }

        return mains;
    }

    private void AttachDetails(Part[] mains, double cw, double ch)
    {
        double BoxDistance(Part a, Part b)
        {
            var dx = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right));
            var dy = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
            return Math.Sqrt(dx * dx + dy * dy);
        }

        var boundaryCache = new Dictionary<int, List<Point>>();
        List<Point> Boundary(Part part)
        {
            if (boundaryCache.TryGetValue(part.Id, out var result))
                return result;
            result = [];
            for (var y = part.Top; y < part.Bottom; y++)
                for (var x = part.Left; x < part.Right; x++)
                    if (Labels[y * Width + x] == part.Id && (x == 0 || y == 0 || x == Width - 1 || y == Height - 1 || Labels[y * Width + x - 1] != part.Id || Labels[y * Width + x + 1] != part.Id || Labels[(y - 1) * Width + x] != part.Id || Labels[(y + 1) * Width + x] != part.Id))
                        result.Add(new Point(x, y));
            boundaryCache.Add(part.Id, result);
            return result;
        }

        double PixelDistance(Part a, Part b)
        {
            var min = double.MaxValue;
            foreach (var p in Boundary(a))
                foreach (var q in Boundary(b))
                {
                    var dx = p.X - q.X;
                    var dy = p.Y - q.Y;
                    min = Math.Min(min, dx * dx + dy * dy);
                }

            return Math.Sqrt(min);
        }

        foreach (var small in Components.Except(mains))
        {
            var ranked = Groups.Values.Select(g => new { group = g, distance = BoxDistance(g.Main, small) }).OrderBy(c => c.distance).ToArray();
            var tie = ranked.Where(c => Math.Abs(c.distance - ranked[0].distance) < .00001).ToArray();
            var chosen = tie.Length == 1 ? tie[0] : tie.OrderBy(c => PixelDistance(c.group.Main, small)).First();
            var far = chosen.distance > .3 * Math.Max(cw, ch);
            var ambiguity = false;
            if (tie.Length > 1)
            {
                var ds = tie.Select(c => PixelDistance(c.group.Main, small)).Order().ToArray();
                ambiguity = ds[1] - ds[0] < 4;
            }

            if (!far)
                chosen.group.Add(small);
            Attachments.Add(new { component = small.Id, small.Area, bounds = new { small.Left, small.Top, small.Right, small.Bottom }, frame = chosen.group.Frame, bboxDistance = chosen.distance, ambiguous = ambiguity, far, assigned = !far });
            if (far || ambiguity)
                Console.WriteLine($"ATTACHMENT REVIEW {System.IO.Path.GetFileName(Path)}: component{small.Id}, frame{chosen.group.Frame}, far={far}, ambiguous={ambiguity}");
        }
    }

    private void Fit(int[] box, int baseline)
    {
        var maxLeft = Groups.Values.Max(g => g.PivotX - g.Left);
        var maxRight = Groups.Values.Max(g => g.Right - g.PivotX);
        var maxAbove = Groups.Values.Max(g => g.PivotY - g.Top);
        var maxBelow = Groups.Values.Max(g => g.Bottom - g.PivotY);
        Scale = Math.Min(Math.Min((32 - box[0]) / maxLeft, (box[0] + box[2] - 32) / maxRight), (baseline - box[1]) / (double)maxAbove);
        if (maxBelow > 0)
            Scale = Math.Min(Scale, (box[1] + box[3] - baseline) / (double)maxBelow);
        if (Scale <= 0 || !double.IsFinite(Scale))
            throw new InvalidOperationException($"{Path}: effects extend below baseline/contentbox; needs explicit review.");
        FitScale = Scale;
    }
}
