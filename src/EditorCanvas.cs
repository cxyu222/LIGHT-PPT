using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LightPPT
{
    public class InsertRequest
    {
        public ElementKind Kind;
        public double X;
        public double Y;
        public double W;
        public double H;
        public bool FlipH;
        public bool FlipV;
    }

    /// <summary>
    /// Interactive slide canvas. Pointer handling, selection frames, resizing and
    /// in-place text editing live here; slide file and inspector logic lives in
    /// MainWindow.
    /// </summary>
    public class EditorCanvas : Canvas
    {
        public event Action SelectionChanged;
        public event Action BeforeGeometryChange;
        public event Action GeometryChanged;
        public event Action GeometryEditFinished;
        public event Action<InsertRequest> InsertRequested;
        public event Action<ElementModel> BeforeTextCommit;
        public event Action<ElementModel, string> TextCommitted;
        public event Action<ElementModel> TextEditEnded;
        public event Action<ElementModel> ChartEditRequested;
        public event Action<ElementModel> MediaPreviewRequested;

        private enum HandleDir { NW, N, NE, E, SE, S, SW, W }

        private PresentationModel _pres;
        private SlideModel _slide;
        private ElementModel _selected;
        private EditorTool _tool = EditorTool.Select;

        private readonly Dictionary<ElementModel, ElementVisual> _visuals =
            new Dictionary<ElementModel, ElementVisual>();
        private Border _selectionBorder;
        private readonly List<Border> _handles = new List<Border>();

        private bool _moving;
        private ElementModel _moveElement;
        private Point _moveStart;
        private double _moveOrigX, _moveOrigY;
        private bool _movePushed;

        private bool _resizing;
        private HandleDir _resizeDir;
        private Point _resizeStart;
        private double _resizeOrigX, _resizeOrigY, _resizeOrigW, _resizeOrigH;
        private bool _resizePushed;

        private bool _inserting;
        private Point _insertStart;
        private Rectangle _insertPreview;

        private ElementModel _editingElement;
        private ElementVisual _editingVisual;
        private TextBox _editBox;
        private bool _endingEdit;

        public EditorCanvas()
        {
            Focusable = true;
            FocusVisualStyle = null;
            ClipToBounds = false;
            SnapsToDevicePixels = false;
            Background = Brushes.White;
            Cursor = Cursors.Arrow;
            UseLayoutRounding = false;

            MouseLeftButtonDown += OnCanvasMouseDown;
            MouseMove += OnCanvasMouseMove;
            MouseLeftButtonUp += OnCanvasMouseUp;
            LostMouseCapture += OnCanvasLostMouseCapture;
        }

        // ------------------------------------------------------------------
        // Public state and commands
        // ------------------------------------------------------------------

        public ElementModel SelectedElement
        {
            get { return _selected; }
        }

        public EditorTool ActiveTool
        {
            get { return _tool; }
        }

        public bool IsEditingText
        {
            get { return _editingElement != null; }
        }

        public void Reload(PresentationModel pres, SlideModel slide, string selectedId)
        {
            // If a caller rebuilds the canvas while inline editing is active,
            // preserve what has been typed rather than silently dropping it.
            if (_editingElement != null)
            {
                ElementModel editing = _editingElement;
                string pending = _editBox == null ? "" : (_editBox.Text ?? "");
                string oldText = editing.Text ?? "";
                EndEditVisuals();
                if (pending != oldText)
                {
                    Action<ElementModel> before = BeforeTextCommit;
                    if (before != null) before(editing);
                    editing.Text = pending;
                }
            }

            _pres = pres;
            _slide = slide;
            _selected = slide == null ? null : slide.FindById(selectedId);
            _inserting = false;
            RemoveSelectionVisuals();
            Children.Clear();
            _visuals.Clear();
            if (pres == null || slide == null) return;

            Width = Math.Max(1, pres.Width);
            Height = Math.Max(1, pres.Height);
            Background = BrushUtil.GetBrush(string.IsNullOrEmpty(slide.Background) ? "#FFFFFF" : slide.Background);
            for (int i = 0; i < slide.Elements.Count; i++)
            {
                ElementModel e = slide.Elements[i];
                ElementVisual visual = new ElementVisual(e);
                Canvas.SetLeft(visual, e.X);
                Canvas.SetTop(visual, e.Y);
                Children.Add(visual);
                _visuals[e] = visual;
            }
            UpdateSelectionVisuals();
            UpdateCursor();
        }

        public void SetTool(EditorTool tool)
        {
            if (_editingElement != null) CommitTextEdit();
            if (_moving || _resizing || _inserting) EndPointerOperation();
            if (tool != EditorTool.Select && _selected != null)
            {
                _selected = null;
                UpdateSelectionVisuals();
                RaiseSelectionChanged();
            }
            _tool = tool;
            UpdateCursor();
        }

        public void SelectElement(ElementModel e)
        {
            if (_editingElement != null) CommitTextEdit();
            if (_selected == e) return;
            _selected = e;
            UpdateSelectionVisuals();
            RaiseSelectionChanged();
        }

        public void ClearSelection()
        {
            if (_editingElement != null) CommitTextEdit();
            if (_selected == null) return;
            _selected = null;
            UpdateSelectionVisuals();
            RaiseSelectionChanged();
        }

        public void RefreshSelectedVisual()
        {
            if (_selected == null) return;
            SyncVisual(_selected);
        }

        /// <summary>
        /// Ends an in-place text edit, applying the text when it changed.
        /// </summary>
        public void CommitTextEdit()
        {
            if (_editingElement == null) return;
            ElementModel e = _editingElement;
            string newText = _editBox == null ? "" : (_editBox.Text ?? "");
            string oldText = e.Text ?? "";
            EndEditVisuals();
            UpdateSelectionVisuals();

            if (newText != oldText)
            {
                Action<ElementModel> before = BeforeTextCommit;
                if (before != null) before(e);
                e.Text = newText;
                Action<ElementModel, string> committed = TextCommitted;
                if (committed != null) committed(e, oldText);
            }
            Action<ElementModel> ended = TextEditEnded;
            if (ended != null) ended(e);
        }

        public bool CancelTextEdit()
        {
            if (_editingElement == null) return false;
            ElementModel e = _editingElement;
            EndEditVisuals();
            UpdateSelectionVisuals();
            Action<ElementModel> ended = TextEditEnded;
            if (ended != null) ended(e);
            return true;
        }

        public void BeginTextEdit(ElementModel e)
        {
            if (e == null || !e.SupportsText || _slide == null) return;
            if (!_slide.Elements.Contains(e)) return;
            if (_editingElement != null) CommitTextEdit();
            if (_moving || _resizing || _inserting) EndPointerOperation();

            ElementVisual visual;
            if (!_visuals.TryGetValue(e, out visual)) return;

            _tool = EditorTool.Select;
            _selected = e;
            RemoveSelectionVisuals();
            _editingElement = e;
            _editingVisual = visual;
            visual.HideText = true;
            visual.InvalidateVisual();

            TextBox box = new TextBox();
            box.Text = e.Text ?? "";
            box.AcceptsReturn = true;
            box.AcceptsTab = false;
            box.TextWrapping = TextWrapping.Wrap;
            box.BorderThickness = new Thickness(0);
            box.Background = Brushes.Transparent;
            box.Foreground = BrushUtil.GetBrush(e.TextColor);
            box.FontFamily = BrushUtil.GetFontFamily(e.FontFamily);
            box.FontSize = Math.Max(1, e.FontSize);
            box.FontWeight = e.Bold ? FontWeights.Bold : FontWeights.Normal;
            box.FontStyle = e.Italic ? FontStyles.Italic : FontStyles.Normal;
            box.Padding = new Thickness(Math.Max(0, e.PadLeft), Math.Max(0, e.PadTop),
                Math.Max(0, e.PadRight), Math.Max(0, e.PadBottom));
            if (e.HAlign == HAlign.Center) box.TextAlignment = TextAlignment.Center;
            else if (e.HAlign == HAlign.Right) box.TextAlignment = TextAlignment.Right;
            else box.TextAlignment = TextAlignment.Left;
            if (e.VAlign == VAlign.Middle) box.VerticalContentAlignment = VerticalAlignment.Center;
            else if (e.VAlign == VAlign.Bottom) box.VerticalContentAlignment = VerticalAlignment.Bottom;
            else box.VerticalContentAlignment = VerticalAlignment.Top;
            box.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            box.CaretBrush = Ui.Accent;
            box.SelectionBrush = BrushUtil.GetBrush("#BBD1FF");
            box.SelectionOpacity = 0.7;
            box.FocusVisualStyle = null;
            box.Width = Math.Max(1, e.W);
            box.Height = Math.Max(1, e.H);
            SpellCheck.SetIsEnabled(box, false);
            Canvas.SetLeft(box, e.X);
            Canvas.SetTop(box, e.Y);
            box.LostKeyboardFocus += OnEditBoxLostKeyboardFocus;
            box.PreviewKeyDown += OnEditBoxPreviewKeyDown;

            _editBox = box;
            Children.Add(box);
            UpdateCursor();
            box.Focus();
            Keyboard.Focus(box);
            box.CaretIndex = box.Text.Length;
        }

        // ------------------------------------------------------------------
        // Selection / frames
        // ------------------------------------------------------------------

        private static readonly HandleDir[] HandleOrder = new HandleDir[]
        {
            HandleDir.NW, HandleDir.N, HandleDir.NE, HandleDir.E,
            HandleDir.SE, HandleDir.S, HandleDir.SW, HandleDir.W
        };

        private static double HandleFx(HandleDir d)
        {
            if (d == HandleDir.NW || d == HandleDir.W || d == HandleDir.SW) return 0;
            if (d == HandleDir.N || d == HandleDir.S) return 0.5;
            return 1;
        }

        private static double HandleFy(HandleDir d)
        {
            if (d == HandleDir.NW || d == HandleDir.N || d == HandleDir.NE) return 0;
            if (d == HandleDir.E || d == HandleDir.W) return 0.5;
            return 1;
        }

        private static Cursor HandleCursor(HandleDir d)
        {
            if (d == HandleDir.NW || d == HandleDir.SE) return Cursors.SizeNWSE;
            if (d == HandleDir.NE || d == HandleDir.SW) return Cursors.SizeNESW;
            if (d == HandleDir.N || d == HandleDir.S) return Cursors.SizeNS;
            return Cursors.SizeWE;
        }

        private void UpdateSelectionVisuals()
        {
            RemoveSelectionVisuals();
            if (_selected == null || _editingElement != null) return;

            _selectionBorder = new Border();
            _selectionBorder.BorderBrush = Ui.Accent;
            _selectionBorder.BorderThickness = new Thickness(1.2);
            _selectionBorder.Background = Brushes.Transparent;
            _selectionBorder.IsHitTestVisible = false;
            Children.Add(_selectionBorder);

            for (int i = 0; i < HandleOrder.Length; i++)
            {
                HandleDir dir = HandleOrder[i];
                Border h = new Border();
                h.Width = 9;
                h.Height = 9;
                h.Background = Brushes.White;
                h.BorderBrush = Ui.Accent;
                h.BorderThickness = new Thickness(1.2);
                h.CornerRadius = new CornerRadius(2);
                h.Cursor = HandleCursor(dir);
                h.Tag = dir;
                h.MouseLeftButtonDown += OnHandleMouseDown;
                h.MouseMove += OnHandleMouseMove;
                h.MouseLeftButtonUp += OnHandleMouseUp;
                h.LostMouseCapture += OnHandleLostMouseCapture;
                _handles.Add(h);
                Children.Add(h);
            }
            UpdateSelectionGeometry();
        }

        private void RemoveSelectionVisuals()
        {
            if (_selectionBorder != null)
            {
                Children.Remove(_selectionBorder);
                _selectionBorder = null;
            }
            for (int i = 0; i < _handles.Count; i++)
            {
                Border h = _handles[i];
                h.MouseLeftButtonDown -= OnHandleMouseDown;
                h.MouseMove -= OnHandleMouseMove;
                h.MouseLeftButtonUp -= OnHandleMouseUp;
                h.LostMouseCapture -= OnHandleLostMouseCapture;
                Children.Remove(h);
            }
            _handles.Clear();
        }

        private void UpdateSelectionGeometry()
        {
            if (_selected == null) return;
            if (_selectionBorder != null)
            {
                Canvas.SetLeft(_selectionBorder, _selected.X);
                Canvas.SetTop(_selectionBorder, _selected.Y);
                _selectionBorder.Width = Math.Max(0.1, _selected.W);
                _selectionBorder.Height = Math.Max(0.1, _selected.H);
            }
            for (int i = 0; i < _handles.Count; i++)
            {
                Border h = _handles[i];
                HandleDir d = (HandleDir)h.Tag;
                Canvas.SetLeft(h, _selected.X + HandleFx(d) * _selected.W - 4.5);
                Canvas.SetTop(h, _selected.Y + HandleFy(d) * _selected.H - 4.5);
            }
        }

        private void SyncVisual(ElementModel e)
        {
            ElementVisual v;
            if (e != null && _visuals.TryGetValue(e, out v))
            {
                Canvas.SetLeft(v, e.X);
                Canvas.SetTop(v, e.Y);
                v.SyncFromModel();
            }
            UpdateSelectionGeometry();
        }

        private void RaiseSelectionChanged()
        {
            Action handler = SelectionChanged;
            if (handler != null) handler();
        }

        private void UpdateCursor()
        {
            if (_editingElement != null)
            {
                Cursor = Cursors.IBeam;
                return;
            }
            if (_tool == EditorTool.Select) Cursor = Cursors.Arrow;
            else if (_tool == EditorTool.Text) Cursor = Cursors.IBeam;
            else Cursor = Cursors.Cross;
        }

        // ------------------------------------------------------------------
        // Canvas pointer handling (selection, move, insert)
        // ------------------------------------------------------------------

        private bool IsLeftDown()
        {
            return Mouse.LeftButton == MouseButtonState.Pressed;
        }

        private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (_slide == null || _pres == null) return;

            if (_editingElement != null) CommitTextEdit();
            Focus();
            Point p = e.GetPosition(this);

            if (_tool != EditorTool.Select)
            {
                _inserting = true;
                _insertStart = p;
                CaptureMouse();
                e.Handled = true;
                return;
            }

            ElementModel hit = HitTestElement(p);
            if (e.ClickCount >= 2)
            {
                if (hit != null)
                {
                    if (_selected != hit) SelectElement(hit);
                    if (hit.SupportsText)
                    {
                        BeginTextEdit(hit);
                        e.Handled = true;
                        return;
                    }
                    if (hit.Kind == ElementKind.Chart)
                    {
                        Action<ElementModel> chartHandler = ChartEditRequested;
                        if (chartHandler != null) chartHandler(hit);
                        e.Handled = true;
                        return;
                    }
                    if (hit.Kind == ElementKind.Video || hit.Kind == ElementKind.Audio)
                    {
                        Action<ElementModel> mediaHandler = MediaPreviewRequested;
                        if (mediaHandler != null) mediaHandler(hit);
                        e.Handled = true;
                        return;
                    }
                }
            }

            if (hit != null)
            {
                if (_selected != hit) SelectElement(hit);
                _moving = true;
                _moveElement = hit;
                _moveStart = p;
                _moveOrigX = hit.X;
                _moveOrigY = hit.Y;
                _movePushed = false;
                CaptureMouse();
                Cursor = Cursors.SizeAll;
                e.Handled = true;
            }
            else
            {
                if (_selected != null) ClearSelection();
                e.Handled = true;
            }
        }

        private void OnCanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (_slide == null || _pres == null) return;
            Point p = e.GetPosition(this);

            if (_inserting)
            {
                if (!IsLeftDown()) return;
                UpdateInsertPreview(p);
                e.Handled = true;
                return;
            }

            if (_moving && _moveElement != null)
            {
                if (!IsLeftDown()) return;
                double dx = p.X - _moveStart.X;
                double dy = p.Y - _moveStart.Y;
                if (!_movePushed)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) < 1.5) return;
                    _movePushed = true;
                    Action before = BeforeGeometryChange;
                    if (before != null) before();
                }
                double maxX = Math.Max(0, _pres.Width - _moveElement.W);
                double maxY = Math.Max(0, _pres.Height - _moveElement.H);
                double nx = Clamp(_moveOrigX + dx, 0, maxX);
                double ny = Clamp(_moveOrigY + dy, 0, maxY);
                if (Math.Abs(nx - _moveElement.X) > 0.0001 || Math.Abs(ny - _moveElement.Y) > 0.0001)
                {
                    _moveElement.X = nx;
                    _moveElement.Y = ny;
                    SyncVisual(_moveElement);
                    Action changed = GeometryChanged;
                    if (changed != null) changed();
                }
                e.Handled = true;
            }
        }

        private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            if (_inserting)
            {
                Point p = e.GetPosition(this);
                FinishInsert(p);
                e.Handled = true;
                return;
            }

            if (_moving)
            {
                bool pushed = _movePushed;
                _moving = false;
                _moveElement = null;
                ReleaseMouseCapture();
                if (pushed)
                {
                    Action done = GeometryEditFinished;
                    if (done != null) done();
                }
                UpdateCursor();
                e.Handled = true;
            }
        }

        private void OnCanvasLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_inserting)
            {
                AbortInsert();
                return;
            }
            if (_moving)
            {
                bool pushed = _movePushed;
                _moving = false;
                _moveElement = null;
                if (pushed)
                {
                    Action done = GeometryEditFinished;
                    if (done != null) done();
                }
                UpdateCursor();
            }
        }

        // ------------------------------------------------------------------
        // Insert preview and finalization
        // ------------------------------------------------------------------

        private ElementKind ToolKind(EditorTool tool)
        {
            if (tool == EditorTool.Text) return ElementKind.Text;
            if (tool == EditorTool.Rect) return ElementKind.Rect;
            if (tool == EditorTool.RoundedRect) return ElementKind.RoundedRect;
            if (tool == EditorTool.Ellipse) return ElementKind.Ellipse;
            if (tool == EditorTool.Triangle) return ElementKind.Triangle;
            return ElementKind.Line;
        }

        private void UpdateInsertPreview(Point p)
        {
            double dx = p.X - _insertStart.X;
            double dy = p.Y - _insertStart.Y;
            if (Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
            if (_insertPreview == null)
            {
                _insertPreview = new Rectangle();
                _insertPreview.Stroke = Ui.Accent;
                _insertPreview.StrokeThickness = 1;
                _insertPreview.StrokeDashArray = new DoubleCollection(new double[] { 4, 3 });
                SolidColorBrush fill = new SolidColorBrush(Color.FromArgb(26, 47, 107, 255));
                fill.Freeze();
                _insertPreview.Fill = fill;
                _insertPreview.IsHitTestVisible = false;
                Children.Add(_insertPreview);
            }
            double x = Math.Min(_insertStart.X, p.X);
            double y = Math.Min(_insertStart.Y, p.Y);
            double w = Math.Abs(dx);
            double h = Math.Abs(dy);
            Canvas.SetLeft(_insertPreview, x);
            Canvas.SetTop(_insertPreview, y);
            _insertPreview.Width = w;
            _insertPreview.Height = h;
        }

        private void RemoveInsertPreview()
        {
            if (_insertPreview != null)
            {
                Children.Remove(_insertPreview);
                _insertPreview = null;
            }
        }

        private void FinishInsert(Point end)
        {
            Point start = _insertStart;
            _inserting = false;
            ReleaseMouseCapture();
            RemoveInsertPreview();

            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            bool dragged = Math.Max(Math.Abs(dx), Math.Abs(dy)) >= 6;
            ElementKind kind = ToolKind(_tool);
            double x, y, w, h;
            bool flipH = false, flipV = false;

            if (!dragged)
            {
                if (kind == ElementKind.Text) { w = 360; h = 72; }
                else if (kind == ElementKind.Line) { w = 240; h = 2; }
                else { w = 180; h = 110; }
                x = start.X;
                y = start.Y;
            }
            else
            {
                x = Math.Min(start.X, end.X);
                y = Math.Min(start.Y, end.Y);
                w = Math.Abs(dx);
                h = Math.Abs(dy);
                if (kind == ElementKind.Line)
                {
                    flipH = dx < 0;
                    flipV = dy < 0;
                    w = Math.Max(8, w);
                    h = Math.Max(2, h);
                }
                else
                {
                    w = Math.Max(16, w);
                    h = Math.Max(16, h);
                }
            }

            double sw = _pres.Width;
            double sh = _pres.Height;
            w = Math.Min(w, Math.Max(1, sw));
            h = Math.Min(h, Math.Max(1, sh));
            x = Clamp(x, 0, Math.Max(0, sw - w));
            y = Clamp(y, 0, Math.Max(0, sh - h));

            InsertRequest req = new InsertRequest();
            req.Kind = kind;
            req.X = x;
            req.Y = y;
            req.W = w;
            req.H = h;
            req.FlipH = flipH;
            req.FlipV = flipV;
            UpdateCursor();
            Action<InsertRequest> handler = InsertRequested;
            if (handler != null) handler(req);
        }

        private void AbortInsert()
        {
            if (!_inserting) return;
            _inserting = false;
            ReleaseMouseCapture();
            RemoveInsertPreview();
            UpdateCursor();
        }

        private void EndPointerOperation()
        {
            if (_inserting) AbortInsert();
            if (_moving)
            {
                _moving = false;
                _moveElement = null;
                ReleaseMouseCapture();
            }
            if (_resizing)
            {
                _resizing = false;
                ReleaseMouseCapture();
            }
        }

        // ------------------------------------------------------------------
        // Resize handles
        // ------------------------------------------------------------------

        private void OnHandleMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_selected == null || _editingElement != null) return;
            Border h = (Border)sender;
            if (h.Tag == null) return;
            if (_editingElement != null) CommitTextEdit();
            _resizing = true;
            _resizeDir = (HandleDir)h.Tag;
            _resizeStart = e.GetPosition(this);
            _resizeOrigX = _selected.X;
            _resizeOrigY = _selected.Y;
            _resizeOrigW = _selected.W;
            _resizeOrigH = _selected.H;
            _resizePushed = false;
            h.CaptureMouse();
            e.Handled = true;
        }

        private void OnHandleMouseMove(object sender, MouseEventArgs e)
        {
            if (!_resizing || _selected == null || _pres == null) return;
            if (!IsLeftDown()) return;
            Point p = e.GetPosition(this);
            double dx = p.X - _resizeStart.X;
            double dy = p.Y - _resizeStart.Y;
            if (!_resizePushed)
            {
                if (Math.Abs(dx) + Math.Abs(dy) < 1.0) return;
                _resizePushed = true;
                Action before = BeforeGeometryChange;
                if (before != null) before();
            }

            double minW = _selected.Kind == ElementKind.Line ? 2 : 8;
            double minH = _selected.Kind == ElementKind.Line ? 2 : 8;
            double nx = _resizeOrigX, ny = _resizeOrigY, nw = _resizeOrigW, nh = _resizeOrigH;
            double right = _resizeOrigX + _resizeOrigW;
            double bottom = _resizeOrigY + _resizeOrigH;

            if (_resizeDir == HandleDir.NW || _resizeDir == HandleDir.W || _resizeDir == HandleDir.SW)
            {
                double maxX = Math.Max(0, right - minW);
                nx = Clamp(_resizeOrigX + dx, 0, maxX);
                nw = Math.Max(minW, right - nx);
            }
            else if (_resizeDir == HandleDir.NE || _resizeDir == HandleDir.E || _resizeDir == HandleDir.SE)
            {
                double maxW = Math.Max(minW, _pres.Width - _resizeOrigX);
                nw = Clamp(_resizeOrigW + dx, minW, maxW);
            }

            if (_resizeDir == HandleDir.NW || _resizeDir == HandleDir.N || _resizeDir == HandleDir.NE)
            {
                double maxY = Math.Max(0, bottom - minH);
                ny = Clamp(_resizeOrigY + dy, 0, maxY);
                nh = Math.Max(minH, bottom - ny);
            }
            else if (_resizeDir == HandleDir.SW || _resizeDir == HandleDir.S || _resizeDir == HandleDir.SE)
            {
                double maxH = Math.Max(minH, _pres.Height - _resizeOrigY);
                nh = Clamp(_resizeOrigH + dy, minH, maxH);
            }

            if (Math.Abs(nx - _selected.X) > 0.0001 || Math.Abs(ny - _selected.Y) > 0.0001 ||
                Math.Abs(nw - _selected.W) > 0.0001 || Math.Abs(nh - _selected.H) > 0.0001)
            {
                _selected.X = nx;
                _selected.Y = ny;
                _selected.W = nw;
                _selected.H = nh;
                SyncVisual(_selected);
                Action changed = GeometryChanged;
                if (changed != null) changed();
            }
        }

        private void OnHandleMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_resizing) return;
            bool pushed = _resizePushed;
            _resizing = false;
            Border h = (Border)sender;
            h.ReleaseMouseCapture();
            if (pushed)
            {
                Action done = GeometryEditFinished;
                if (done != null) done();
            }
            e.Handled = true;
        }

        private void OnHandleLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_resizing) return;
            bool pushed = _resizePushed;
            _resizing = false;
            if (pushed)
            {
                Action done = GeometryEditFinished;
                if (done != null) done();
            }
        }

        // ------------------------------------------------------------------
        // Hit testing
        // ------------------------------------------------------------------

        private ElementModel HitTestElement(Point p)
        {
            if (_slide == null) return null;
            for (int i = _slide.Elements.Count - 1; i >= 0; i--)
            {
                ElementModel e = _slide.Elements[i];
                if (HitElement(e, p)) return e;
            }
            return null;
        }

        private static bool HitElement(ElementModel e, Point p)
        {
            if (e == null) return false;
            if (e.Kind == ElementKind.Line)
            {
                double x1 = e.FlipH ? e.X + e.W : e.X;
                double x2 = e.FlipH ? e.X : e.X + e.W;
                double y1 = e.FlipV ? e.Y + e.H : e.Y;
                double y2 = e.FlipV ? e.Y : e.Y + e.H;
                double tolerance = Math.Max(6, e.StrokeWidth / 2.0 + 4);
                double minX = Math.Min(x1, x2) - tolerance;
                double maxX = Math.Max(x1, x2) + tolerance;
                double minY = Math.Min(y1, y2) - tolerance;
                double maxY = Math.Max(y1, y2) + tolerance;
                if (p.X < minX || p.X > maxX || p.Y < minY || p.Y > maxY) return false;
                return PointToSegmentDistance(p, new Point(x1, y1), new Point(x2, y2)) <= tolerance;
            }
            return p.X >= e.X && p.Y >= e.Y && p.X <= e.X + e.W && p.Y <= e.Y + e.H;
        }

        private static double PointToSegmentDistance(Point p, Point a, Point b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            if (len2 <= 0.000001) return Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));
            double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            double qx = a.X + t * dx;
            double qy = a.Y + t * dy;
            return Math.Sqrt((p.X - qx) * (p.X - qx) + (p.Y - qy) * (p.Y - qy));
        }

        private static double Clamp(double v, double min, double max)
        {
            if (max < min) max = min;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        // ------------------------------------------------------------------
        // In-place text editing
        // ------------------------------------------------------------------

        private void OnEditBoxLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_endingEdit || _editBox == null) return;
            CommitTextEdit();
        }

        private void OnEditBoxPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_editBox == null) return;
            if (e.Key == Key.Escape)
            {
                CancelTextEdit();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                CommitTextEdit();
                e.Handled = true;
            }
        }

        private void EndEditVisuals()
        {
            _endingEdit = true;
            ElementVisual visual = _editingVisual;
            TextBox box = _editBox;
            _editingElement = null;
            _editingVisual = null;
            _editBox = null;
            if (box != null)
            {
                box.LostKeyboardFocus -= OnEditBoxLostKeyboardFocus;
                box.PreviewKeyDown -= OnEditBoxPreviewKeyDown;
                Children.Remove(box);
            }
            if (visual != null)
            {
                visual.HideText = false;
                visual.InvalidateVisual();
            }
            _endingEdit = false;
            UpdateCursor();
        }
    }
}
