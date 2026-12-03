using System.Windows;
using System.Windows.Media;
using WriterForge.Math.Rendering;

namespace WriterForge.Math.Model
{
    /// <summary>
    /// Grid of rows × cols of <see cref="MathRow"/> cells with optional fences
    /// (parentheses/brackets/none), column spacing and divider lines.
    /// </summary>
    public class MathMatrix : MathNode
    {
        public int Rows { get; }
        public int Cols { get; }
        private readonly List<List<MathRow>> _cells;

        public string LeftFence { get; set; } = "(";
        public string RightFence { get; set; } = ")";
        public bool HasFences { get; set; } = true;
        /// <summary>Horizontal divider drawn after this row index (-1 = none).</summary>
        public int HDividerAfter { get; set; } = -1;
        /// <summary>Vertical divider drawn after this column index (-1 = none).</summary>
        public int VDividerAfter { get; set; } = -1;

        private MathMatrix(int rows, int cols)
        {
            Rows = rows; Cols = cols;
            _cells = new List<List<MathRow>>(rows);
            for (var r = 0; r < rows; r++)
            {
                var row = new List<MathRow>(cols);
                for (var c = 0; c < cols; c++) row.Add(new MathRow());
                _cells.Add(row);
            }
        }

        public static MathMatrix Create(int rows, int cols) => new(rows, cols);

        public MathRow Cell(int r, int c)
        {
            var cell = _cells[r][c];
            cell.Parent = this;
            return cell;
        }

        public override IEnumerable<MathNode> Children() => _cells.SelectMany(r => r);

        private List<(MathRow Cell, double X, double Y, double W, double H)>? _layout;
        /// <summary>Cell placements from the last <see cref="Measure"/> — used by hit-testing.</summary>
        public IReadOnlyList<(MathRow Cell, double X, double Y, double W, double H)>? LastLayout => _layout;

        public override void InvalidateLayout()
        {
            _layout = null;
            base.InvalidateLayout();
        }
        private double[] _colX = Array.Empty<double>();
        private double[] _rowY = Array.Empty<double>();
        private double[] _colW = Array.Empty<double>();
        private double[] _rowH = Array.Empty<double>();
        private Size _size;

        public override Size Measure(MathRenderContext ctx)
        {
            _colW = new double[Cols];
            _rowH = new double[Rows];
            var sizes = new Size[Rows, Cols];
            for (var r = 0; r < Rows; r++)
                for (var c = 0; c < Cols; c++)
                {
                    var s = Cell(r, c).Measure(ctx);
                    sizes[r, c] = s;
                    _colW[c] = System.Math.Max(_colW[c], s.Width);
                    _rowH[r] = System.Math.Max(_rowH[r], s.Height);
                }
            var colGap = ctx.FontSize * 0.9;
            var rowGap = ctx.FontSize * 0.4;
            var fenceW = HasFences ? ctx.FontSize * 0.7 : 0;
            _size = new Size(
                _colW.Sum() + (Cols - 1) * colGap + fenceW * 2 + ctx.FontSize * 0.3,
                _rowH.Sum() + (Rows - 1) * rowGap + ctx.FontSize * 0.25);
            Baseline = _rowH.Length > 0 ? _rowH[0] * 0.7 : _size.Height * 0.7;

            _colX = new double[Cols];
            _rowY = new double[Rows];
            var x = fenceW + ctx.FontSize * 0.15;
            for (var c = 0; c < Cols; c++) { _colX[c] = x; x += _colW[c] + colGap; }
            var y = ctx.FontSize * 0.12;
            for (var r = 0; r < Rows; r++) { _rowY[r] = y; y += _rowH[r] + rowGap; }

            _layout = new List<(MathRow, double, double, double, double)>();
            for (var r = 0; r < Rows; r++)
                for (var c = 0; c < Cols; c++)
                    _layout.Add((Cell(r, c), _colX[c] + (_colW[c] - sizes[r, c].Width) / 2,
                        _rowY[r] + (_rowH[r] - sizes[r, c].Height) / 2,
                        sizes[r, c].Width, sizes[r, c].Height));
            return _size;
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            if (_layout is null) Measure(ctx);
            var fenceSize = System.Math.Max(ctx.FontSize, _size.Height * 0.9);
            var fctx = ctx.AtSize(fenceSize);
            if (HasFences)
            {
                var mid = y + _size.Height / 2;
                var lft = fctx.Text(LeftFence, MathTextKind.Upright);
                var rgt = fctx.Text(RightFence, MathTextKind.Upright);
                dc.DrawText(lft, new Point(x + ctx.FontSize * 0.08, mid - lft.Height / 2 + lft.Baseline * 0.5));
                dc.DrawText(rgt, new Point(x + _size.Width - rgt.Width - ctx.FontSize * 0.08, mid - rgt.Height / 2 + rgt.Baseline * 0.5));
            }
            var pen = new Pen(ctx.Ink, System.Math.Max(0.8, ctx.FontSize * 0.045));
            pen.Freeze();
            if (VDividerAfter >= 0 && VDividerAfter < Cols - 1)
            {
                var vx = x + _colX[VDividerAfter + 1] - ctx.FontSize * 0.45;
                dc.DrawLine(pen, new Point(vx, y), new Point(vx, y + _size.Height));
            }
            if (HDividerAfter >= 0 && HDividerAfter < Rows - 1)
            {
                var hy = y + _rowY[HDividerAfter + 1] - ctx.FontSize * 0.2;
                dc.DrawLine(pen, new Point(x, hy), new Point(x + _size.Width, hy));
            }
            foreach (var (cell, cx, cy, _, _) in _layout!)
                cell.Render(dc, ctx, x + cx, y + cy);
        }
    }
}
