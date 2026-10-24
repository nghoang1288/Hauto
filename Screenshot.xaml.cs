using Hauto.Model;

using Hauto.ViewModel;

using Microsoft.Win32;

using System;

using System.Collections.Generic;

using System.IO;

using System.Linq;

using System.Text.Json;

using System.Text.RegularExpressions;

using System.Threading;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Input;

using System.Windows.Media;

using System.Windows.Media.Imaging;

using System.Windows.Shapes;



namespace Hauto

{

    public partial class Screenshot : Window

    {

        private readonly SaveFileDialog _saveFileDialog = new();

        private Rectangle? _dragRectangle;

        private Point _startPoint;

        private Point _lastPoint;

        private CroppedBitmap? _croppedBitmap;

        private string _lastSavedImageName = string.Empty;

        private bool _isCoordinatePinned;

        private int _currentX;

        private int _currentY;

        private bool _suppressAutoComplete;
        private static readonly double[] ZoomSteps = new[] { 0.25, 0.35, 0.5, 0.75, 1.0, 1.5, 2.0, 3.0, 4.0, 6.0, 8.0 };
        private bool _isFitMode = true;
        private double _currentZoom = 1.0;
        private Point _panStartMouse;
        private Point _panStartScroll;
        private bool _isPanning;



        public ProfileDetail? Currentprofile { get; set; }



        public Screenshot()

        {

            InitializeComponent();

            IsVisibleChanged += Screenshot_IsVisibleChanged;



            DataObject.AddPastingHandler(WorkflowEditor, (s, e) =>

            {

                if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))

                {

                    string pasted = (string)e.DataObject.GetData(DataFormats.UnicodeText);

                    if (pasted.Contains('\t'))

                    {

                        string converted = pasted.Replace("\t", "    ");

                        var dataObj = new DataObject();

                        dataObj.SetData(DataFormats.UnicodeText, converted);

                        e.DataObject = dataObj;

                    }

                }

            });

        }



        private void Screenshot_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                RestoreStudioBounds();
                var vm = GetMainViewModel();
                if (!string.IsNullOrWhiteSpace(vm?.SelectedWorkflow))
                {
                    RefreshWorkflowList(vm.SelectedWorkflow);
                }

            }

        }



        public void RefreshWorkflowEditor(string? selectName = null)
        {
            var viewModel = GetMainViewModel();
            string target = selectName ?? viewModel?.SelectedWorkflow ?? SelectedWorkflowName();
            RefreshWorkflowList(target);
        }



        private void canDraw_MouseDown(object sender, MouseButtonEventArgs e)

        {
            if (e.ChangedButton != MouseButton.Left) return;

            _startPoint = Mouse.GetPosition(canDraw);

            _lastPoint = _startPoint;



            if (_dragRectangle != null)

            {

                canDraw.Children.Remove(_dragRectangle);

            }



            _dragRectangle = new Rectangle

            {

                Width = 1,

                Height = 1,

                Stroke = Brushes.Red,

                StrokeThickness = Math.Max(1.0, 2.0 / _currentZoom),

                Fill = new SolidColorBrush(Color.FromArgb(40, 255, 0, 0)),

                Cursor = Cursors.Cross

            };



            canDraw.Children.Add(_dragRectangle);

            Canvas.SetLeft(_dragRectangle, _startPoint.X);

            Canvas.SetTop(_dragRectangle, _startPoint.Y);



            canDraw.MouseMove += canDraw_MouseMove;

            canDraw.MouseUp += canDraw_MouseUp;

            canDraw.CaptureMouse();

        }



        private void canDraw_MouseMove(object sender, MouseEventArgs e)

        {

            if (_dragRectangle == null)

            {

                return;

            }



            _lastPoint = Mouse.GetPosition(canDraw);

            _dragRectangle.Width = Math.Abs(_lastPoint.X - _startPoint.X);

            _dragRectangle.Height = Math.Abs(_lastPoint.Y - _startPoint.Y);

            Canvas.SetLeft(_dragRectangle, Math.Min(_lastPoint.X, _startPoint.X));

            Canvas.SetTop(_dragRectangle, Math.Min(_lastPoint.Y, _startPoint.Y));

        }



        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)

        {

            SaveStudioBounds();

            GetMainViewModel()?.SaveData();

            e.Cancel = true;

            Visibility = Visibility.Hidden;

        }



        private void Window_Loaded(object sender, RoutedEventArgs e)

        {

            RestoreStudioBounds();

            RefreshWorkflowList();

        }





        protected override void OnLocationChanged(EventArgs e)

        {

            base.OnLocationChanged(e);

            if (IsLoaded && Visibility == Visibility.Visible && WindowState != WindowState.Minimized)

            {

                SaveStudioBounds();

            }

        }



        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)

        {

            base.OnRenderSizeChanged(sizeInfo);

            if (IsLoaded && Visibility == Visibility.Visible && WindowState != WindowState.Minimized)

            {

                SaveStudioBounds();

            }

        }



        public void RestoreStudioBounds()

        {

            var vm = GetMainViewModel();

            if (vm?.SettingData == null)

            {

                return;

            }



            var setting = vm.SettingData;

            if (setting.StudioWidth >= MinWidth && setting.StudioHeight >= MinHeight &&

                MainWindow.IsWindowVisibleOnAnyScreen(setting.StudioLeft, setting.StudioTop, setting.StudioWidth, setting.StudioHeight))

            {

                WindowStartupLocation = WindowStartupLocation.Manual;

                Left = setting.StudioLeft;

                Top = setting.StudioTop;

                Width = setting.StudioWidth;

                Height = setting.StudioHeight;

            }

            else

            {

                WindowStartupLocation = WindowStartupLocation.CenterScreen;

            }



            if (setting.StudioState == WindowState.Maximized)

            {

                WindowState = WindowState.Maximized;

            }

        }



        public void SaveStudioBounds()

        {

            if (Visibility != Visibility.Visible || WindowState == WindowState.Minimized)

            {

                return;

            }



            var vm = GetMainViewModel();

            if (vm?.SettingData == null)

            {

                return;

            }



            var setting = vm.SettingData;

            if (WindowState == WindowState.Maximized)

            {

                var rb = RestoreBounds;

                if (!double.IsNaN(rb.Width) && rb.Width >= MinWidth && rb.Left > -10000 && rb.Top > -10000)

                {

                    setting.StudioLeft = rb.Left;

                    setting.StudioTop = rb.Top;

                    setting.StudioWidth = rb.Width;

                    setting.StudioHeight = rb.Height;

                }

                setting.StudioState = WindowState.Maximized;

            }

            else if (WindowState == WindowState.Normal)

            {

                if (Left > -10000 && Top > -10000 && Width >= MinWidth && Height >= MinHeight &&

                    MainWindow.IsWindowVisibleOnAnyScreen(Left, Top, Width, Height))

                {

                    setting.StudioLeft = Left;

                    setting.StudioTop = Top;

                    setting.StudioWidth = Width;

                    setting.StudioHeight = Height;

                    setting.StudioState = WindowState.Normal;

                }

            }

        }



        public void SetScreenshotImage(BitmapSource bitmapSource)

        {

            image.Source = bitmapSource;

            canDraw.Width = bitmapSource.PixelWidth;

            canDraw.Height = bitmapSource.PixelHeight;

            image.Width = bitmapSource.PixelWidth;

            image.Height = bitmapSource.PixelHeight;

            image.UpdateLayout();

        }



        private Point GetPixelCoordinates(Point posOnCanvas)

        {

            if (image.Source is BitmapSource source && image.ActualWidth > 0 && image.ActualHeight > 0)

            {

                double scaleX = (double)source.PixelWidth / image.ActualWidth;

                double scaleY = (double)source.PixelHeight / image.ActualHeight;



                int px = (int)Math.Round(posOnCanvas.X * scaleX);

                int py = (int)Math.Round(posOnCanvas.Y * scaleY);



                px = Math.Clamp(px, 0, source.PixelWidth - 1);

                py = Math.Clamp(py, 0, source.PixelHeight - 1);



                return new Point(px, py);

            }



            return posOnCanvas;

        }



        private void canDraw_MouseUp(object sender, MouseButtonEventArgs e)

        {

            canDraw.ReleaseMouseCapture();

            canDraw.MouseMove -= canDraw_MouseMove;

            canDraw.MouseUp -= canDraw_MouseUp;



            if (image.Source is not BitmapSource source)

            {

                return;

            }



            Point p1 = GetPixelCoordinates(_startPoint);

            Point p2 = GetPixelCoordinates(_lastPoint);



            int x1 = (int)Math.Min(p1.X, p2.X);

            int y1 = (int)Math.Min(p1.Y, p2.Y);

            int x2 = (int)Math.Max(p1.X, p2.X);

            int y2 = (int)Math.Max(p1.Y, p2.Y);

            int width = Math.Min(source.PixelWidth - x1, Math.Abs(x2 - x1) + 1);

            int height = Math.Min(source.PixelHeight - y1, Math.Abs(y2 - y1) + 1);



            if (width > 0 && height > 0)

            {

                _croppedBitmap = new CroppedBitmap(source, new Int32Rect(x1, y1, width, height));

                Area.Content = $"{x1},{y1},{x2},{y2} ({width}x{height}px)";

            }

        }



        private void SaveAsCommand_CanExecute(object sender, CanExecuteRoutedEventArgs e)

        {

            e.CanExecute = true;

        }



        private static string ResolveImagesDirectory(string? workflowName = null)

        {

            string baseDir = AppContext.BaseDirectory;

            string rootDir = System.IO.Path.Combine(baseDir, "Images");

            if (!Directory.Exists(rootDir))

            {

                string current = System.IO.Path.Combine(Directory.GetCurrentDirectory(), "Images");

                if (Directory.Exists(current))

                {

                    rootDir = current;

                }

                else

                {

                    Directory.CreateDirectory(rootDir);

                }

            }



            WorkflowEditorHelper.EnsureWorkflowImageDirectories(string.IsNullOrWhiteSpace(workflowName) ? null : new[] { workflowName });



            if (!string.IsNullOrWhiteSpace(workflowName))

            {

                string targetDir = System.IO.Path.Combine(rootDir, workflowName.Trim());

                if (!Directory.Exists(targetDir))

                {

                    Directory.CreateDirectory(targetDir);

                }

                return System.IO.Path.GetFullPath(targetDir);

            }



            return System.IO.Path.GetFullPath(rootDir);

        }



        private void SaveAsCommand_Executed(object sender, ExecutedRoutedEventArgs e)

        {

            _saveFileDialog.Filter = "Image Files|*.png|All files (*.*)|*.*";

            _saveFileDialog.DefaultExt = "png";



            if (_croppedBitmap == null)

            {

                MessageBox.Show("No crop selected.", "Save", MessageBoxButton.OK, MessageBoxImage.Warning);

                return;

            }



            string workflowName = SelectedWorkflowName();

            string imagesDir = ResolveImagesDirectory(workflowName);

            _saveFileDialog.InitialDirectory = imagesDir;

            _saveFileDialog.RestoreDirectory = true;

            if (!string.IsNullOrWhiteSpace(_saveFileDialog.FileName))

            {

                _saveFileDialog.FileName = System.IO.Path.GetFileName(_saveFileDialog.FileName);

            }



            if (_saveFileDialog.ShowDialog() != true)

            {

                return;

            }



            try

            {

                Point p1 = GetPixelCoordinates(_startPoint);

                Point p2 = GetPixelCoordinates(_lastPoint);



                int x1 = (int)Math.Min(p1.X, p2.X);

                int y1 = (int)Math.Min(p1.Y, p2.Y);

                int x2 = (int)Math.Max(p1.X, p2.X);

                int y2 = (int)Math.Max(p1.Y, p2.Y);



                string coordValue = $"{x1},{y1},{x2},{y2}";



                BitmapMetadata? metadata = null;

                try

                {

                    metadata = new BitmapMetadata("png");

                    metadata.SetQuery("/tEXt/CropCoordinates", coordValue);

                }

                catch

                {

                    metadata = null;

                }



                var encoder = new PngBitmapEncoder();

                var frame = metadata == null

                    ? BitmapFrame.Create(_croppedBitmap)

                    : BitmapFrame.Create(_croppedBitmap, null, metadata, null);



                encoder.Frames.Add(frame);

                using (var stream = new FileStream(_saveFileDialog.FileName, FileMode.Create))

                {

                    encoder.Save(stream);

                }



                try

                {

                    var metaPath = System.IO.Path.ChangeExtension(_saveFileDialog.FileName, ".meta.json");

                    var metaObject = new

                    {

                        crop = new { x1, y1, x2, y2 },

                        searchPadding = 10

                    };

                    File.WriteAllText(metaPath, JsonSerializer.Serialize(metaObject));

                }

                catch

                {

                }



                string fileNameWithoutExtension = System.IO.Path.GetFileNameWithoutExtension(_saveFileDialog.FileName);

                _lastSavedImageName = fileNameWithoutExtension;

                GetMainViewModel()?.InvalidateTemplateCache(fileNameWithoutExtension);

                WorkflowEditorHelper.InvalidateThumbnail(fileNameWithoutExtension);

                Area.Content = $"{x1},{y1},{x2},{y2}";

                WorkflowEditorStatus.Content = "Saved " + fileNameWithoutExtension + ".png";

            }

            catch (Exception ex)

            {

                MessageBox.Show("Failed to save image: " + ex.Message, "Save", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }



        private static readonly SolidColorBrush CyanCoordBrush = CreateFrozenCoordBrush(0x38, 0xBD, 0xF8);

        private static readonly SolidColorBrush PinCoordBrush = CreateFrozenCoordBrush(0xFB, 0xBF, 0x24);



        private static SolidColorBrush CreateFrozenCoordBrush(byte r, byte g, byte b)

        {

            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));

            brush.Freeze();

            return brush;

        }



        private void ToggleCoordinatePin(int x, int y)

        {

            _isCoordinatePinned = !_isCoordinatePinned;

            if (_isCoordinatePinned)

            {

                _currentX = x;

                _currentY = y;

                Cordinates.Content = $"{_currentX} : {_currentY} [PIN]";

                Cordinates.Foreground = PinCoordBrush;

                Cordinates.FontWeight = FontWeights.Bold;

            }

            else

            {

                Cordinates.Foreground = CyanCoordBrush;

                Cordinates.FontWeight = FontWeights.SemiBold;

                Cordinates.Content = $"{x} : {y}";

            }

        }



        private void Cordinates_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

        {

            ToggleCoordinatePin(_currentX, _currentY);

        }



        private void canDraw_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

        {

            if (image.Source != null)

            {

                var pt = GetPixelCoordinates(e.GetPosition(image));

                ToggleCoordinatePin((int)pt.X, (int)pt.Y);

            }

        }



        private async void Button_Click(object sender, RoutedEventArgs e)

        {

            if (Currentprofile?.Client == null || Currentprofile.Device == null)

            {

                MessageBox.Show("ADB is not connected.", "Capture", MessageBoxButton.OK, MessageBoxImage.Warning);

                return;

            }



            try

            {

                var vm = GetMainViewModel();

                System.Drawing.Bitmap? bitmap = vm != null

                    ? await vm.CaptureProfileImageAsync(Currentprofile, CancellationToken.None)

                    : null;



                bitmap ??= (System.Drawing.Bitmap)await Currentprofile.Client.GetFrameBufferAsync(Currentprofile.Device, CancellationToken.None);

                if (bitmap != null)

                {

                    using (bitmap)

                    {

                        var bs = ConvertBitmap(bitmap);

                        SetScreenshotImage(bs);

                    }

                }

            }

            catch (Exception ex)

            {

                MessageBox.Show("Failed to capture: " + ex.Message, "Capture", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }



        private void AreaBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                Area_MouseDoubleClick(sender, e);
            }
        }

        private void Area_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            try
            {
                if (Area.Content is string text && !string.IsNullOrWhiteSpace(text))
                {
                    if (text.Contains("X1,Y1", StringComparison.OrdinalIgnoreCase))
                    {
                        WorkflowEditorStatus.Content = "Chưa có tọa độ crop!";
                        return;
                    }

                    int paren = text.IndexOf(" (");
                    string coords = paren > 0 ? text.Substring(0, paren).Trim() : text.Trim();

                    if (string.IsNullOrWhiteSpace(coords)) return;

                    bool isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                    string copyText = isCtrl ? $"region=({coords})" : coords;

                    bool ok = false;
                    for (int i = 0; i < 5; i++)
                    {
                        try
                        {
                            Clipboard.SetDataObject(copyText, true);
                            ok = true;
                            break;
                        }
                        catch (System.Runtime.InteropServices.ExternalException)
                        {
                            System.Threading.Thread.Sleep(50);
                        }
                        catch
                        {
                            break;
                        }
                    }

                    if (ok)
                    {
                        WorkflowEditorStatus.Content = "Copied: " + copyText;
                    }
                    else
                    {
                        WorkflowEditorStatus.Content = "Không thể copy vào Clipboard (đang bị ứng dụng khác khóa)";
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }



        private void image_MouseMove(object sender, MouseEventArgs e)

        {

            if (image.Source != null)

            {

                var pt = GetPixelCoordinates(e.GetPosition(image));

                int x = (int)pt.X;

                int y = (int)pt.Y;



                if (!_isCoordinatePinned)

                {

                    _currentX = x;

                    _currentY = y;

                    Cordinates.Content = $"{x} : {y}";

                }

            }

        }



        public static BitmapSource ConvertBitmap(System.Drawing.Bitmap bitmap)

        {

            var bitmapData = bitmap.LockBits(

                new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height),

                System.Drawing.Imaging.ImageLockMode.ReadOnly,

                System.Drawing.Imaging.PixelFormat.Format32bppArgb);



            try

            {

                var bitmapSource = BitmapSource.Create(

                    bitmapData.Width,

                    bitmapData.Height,

                    96,

                    96,

                    PixelFormats.Bgra32,

                    null,

                    bitmapData.Scan0,

                    bitmapData.Stride * bitmapData.Height,

                    bitmapData.Stride);



                bitmapSource.Freeze();

                return bitmapSource;

            }

            finally

            {

                bitmap.UnlockBits(bitmapData);

            }

        }



        private MainViewModel? GetMainViewModel()

        {

            return Application.Current.MainWindow?.DataContext as MainViewModel;

        }



        private string SelectedWorkflowName()

        {

            if (WorkflowNameCombo.SelectedItem is string str && !string.IsNullOrWhiteSpace(str))

            {

                return str;

            }



            if (WorkflowNameCombo.SelectedItem is ComboBoxItem item && item.Content is string text && !string.IsNullOrWhiteSpace(text))

            {

                return text;

            }



            if (!string.IsNullOrWhiteSpace(WorkflowNameCombo.Text))

            {

                return WorkflowNameCombo.Text.Trim();

            }



            var vm = GetMainViewModel();

            if (vm != null && !string.IsNullOrWhiteSpace(vm.SelectedWorkflow))

            {

                return vm.SelectedWorkflow;

            }



            return "Skip";

        }



        public void RefreshWorkflowList(string? selectName = null)
        {
            var viewModel = GetMainViewModel();
            if (viewModel == null || WorkflowNameCombo == null) return;

            viewModel.RefreshAvailableWorkflows();
            var current = selectName ?? (!string.IsNullOrWhiteSpace(viewModel.SelectedWorkflow) ? viewModel.SelectedWorkflow : SelectedWorkflowName());



            WorkflowNameCombo.SelectionChanged -= WorkflowNameCombo_SelectionChanged;

            WorkflowNameCombo.Items.Clear();



            foreach (var wf in viewModel.AvailableWorkflows)

            {

                WorkflowNameCombo.Items.Add(wf);

            }



            if (!string.IsNullOrWhiteSpace(current) && WorkflowNameCombo.Items.Contains(current))

            {

                WorkflowNameCombo.SelectedItem = current;

            }

            else if (WorkflowNameCombo.Items.Count > 0)

            {

                WorkflowNameCombo.SelectedIndex = 0;

            }

            WorkflowNameCombo.SelectionChanged += WorkflowNameCombo_SelectionChanged;



            LoadSelectedWorkflow();

        }



        private void WorkflowNameCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadSelectedWorkflow();
            var name = SelectedWorkflowName();
            var vm = GetMainViewModel();
            if (vm != null && !string.IsNullOrWhiteSpace(name) && vm.SelectedWorkflow != name)
            {
                vm.SelectedWorkflow = name;
            }
        }



        private void LoadSelectedWorkflow()

        {

            var viewModel = GetMainViewModel();

            if (viewModel == null || WorkflowEditor == null)

            {

                return;

            }



            var name = SelectedWorkflowName();

            _suppressAutoComplete = true;

            try

            {

                WorkflowEditor.Text = viewModel.GetWorkflowText(name);

            }

            finally

            {

                _suppressAutoComplete = false;

            }

            WorkflowEditorStatus.Content = "Loaded " + name;

        }



        private string GetPreferredImageName()

        {

            if (!string.IsNullOrWhiteSpace(_lastSavedImageName))

            {

                return _lastSavedImageName;

            }



            var available = WorkflowEditorHelper.GetAvailableImageNames();

            return available.Count > 0 ? available[0] : "image_name";

        }



        private void WorkflowNew_Click(object sender, RoutedEventArgs e)

        {

            string imageName = GetPreferredImageName();

            WorkflowNameCombo.Text = "NewWorkflow";

            _suppressAutoComplete = true;

            try

            {

                WorkflowEditor.Text = "loop:" + Environment.NewLine +

                                      "    scan:" + Environment.NewLine +

                                      "        " + BuildClickSnippet(imageName) + Environment.NewLine +

                                      "    wait(1)";

            }

            finally

            {

                _suppressAutoComplete = false;

            }

            WorkflowEditorStatus.Content = "New workflow draft. Set name and click Save.";

        }



        private void WorkflowSave_Click(object sender, RoutedEventArgs e)

        {

            var viewModel = GetMainViewModel();

            if (viewModel == null)

            {

                WorkflowEditorStatus.Content = "Main window is not ready";

                return;

            }



            string scriptText = WorkflowEditor.Text;

            if (!WorkflowEditorHelper.ValidateSyntax(scriptText, out string syntaxError))

            {

                MessageBox.Show(syntaxError, "Lỗi cú pháp Workflow", MessageBoxButton.OK, MessageBoxImage.Error);

                WorkflowEditorStatus.Content = syntaxError;

                return;

            }



            var name = SelectedWorkflowName();
            if (string.IsNullOrWhiteSpace(name))
            {
                name = "NewWorkflow";
            }

            try
            {
                bool success = viewModel.SaveWorkflow(name, scriptText);
                if (success)
                {
                    RefreshWorkflowList(name);
                    WorkflowEditorStatus.Content = "Saved " + name;
                }
                else
                {
                    WorkflowEditorStatus.Content = "Save failed: could not write file";
                    MessageBox.Show($"Failed to save workflow '{name}'. Check file permissions or disk space.", "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                WorkflowEditorStatus.Content = "Save error: " + ex.Message;
                MessageBox.Show($"Error saving workflow: {ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void WorkflowDelete_Click(object sender, RoutedEventArgs e)
        {
            var viewModel = GetMainViewModel();
            if (viewModel == null)
            {
                WorkflowEditorStatus.Content = "Main window is not ready";
                return;
            }

            var name = SelectedWorkflowName();
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            if (MessageBox.Show($"Delete workflow '{name}' permanently?", "Workflow", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            bool deleted = viewModel.DeleteWorkflow(name);
            if (deleted)
            {
                RefreshWorkflowList(null);
                WorkflowEditor.Text = "# Select or create a workflow";
                WorkflowEditorStatus.Content = "Deleted " + name;
            }
            else
            {
                WorkflowEditorStatus.Content = "Delete failed: file not found or protected";
            }
        }



        private void WorkflowSuggest_Click(object sender, RoutedEventArgs e)

        {

            string imageName = GetPreferredImageName();

            string suggestion = "# Suggestions" + Environment.NewLine +

                                BuildClickSnippet(imageName) + Environment.NewLine +

                                $"click(\"{EscapeWorkflowString(imageName)}\", region=full, wait=1)" + Environment.NewLine +

                                $"if exists(\"{EscapeWorkflowString(imageName)}\", region=auto):" + Environment.NewLine +

                                $"    {BuildClickSnippet(imageName)}" + Environment.NewLine +

                                $"swipe(100, 500, 100, 200, duration=300, wait=1)" + Environment.NewLine +

                                $"key(\"back\", wait=1)" + Environment.NewLine +

                                $"text(\"my_text\", wait=1)";

            InsertWorkflowText(suggestion + Environment.NewLine);

            WorkflowEditorStatus.Content = "Inserted suggestions";

        }



        private void WorkflowInsertClick_Click(object sender, RoutedEventArgs e)

        {

            string imageName = GetPreferredImageName();

            InsertWorkflowText(BuildClickSnippet(imageName) + Environment.NewLine);

            WorkflowEditorStatus.Content = "Inserted click snippet";

        }



        private void WorkflowInsertTap_Click(object sender, RoutedEventArgs e)

        {

            InsertWorkflowText($"tap({_currentX}, {_currentY}, wait=1)");

            WorkflowEditorStatus.Content = $"Inserted tap({_currentX}, {_currentY})";

        }



        private void WorkflowInsertUntilClick_Click(object sender, RoutedEventArgs e)

        {

            string imageName = GetPreferredImageName();

            InsertWorkflowText($"until_click(\"{EscapeWorkflowString(imageName)}\", region=auto, wait=2)" + Environment.NewLine);

            WorkflowEditorStatus.Content = "Inserted until_click snippet";

        }



        private void WorkflowInsertIfExists_Click(object sender, RoutedEventArgs e)

        {

            string imageName = GetPreferredImageName();

            string snippet = $"if exists(\"{EscapeWorkflowString(imageName)}\", region=auto):" + Environment.NewLine +

                             $"    tap({_currentX}, {_currentY}, wait=1)" + Environment.NewLine;

            InsertWorkflowText(snippet);

            WorkflowEditorStatus.Content = "Inserted if exists snippet";

        }



        private void WorkflowInsertWait_Click(object sender, RoutedEventArgs e)

        {

            InsertWorkflowText("wait(1)" + Environment.NewLine);

            WorkflowEditorStatus.Content = "Inserted wait(1)";

        }



        private void WorkflowInsertLoopScan_Click(object sender, RoutedEventArgs e)

        {

            InsertWorkflowText("loop:" + Environment.NewLine + "    scan:" + Environment.NewLine);

            WorkflowEditorStatus.Content = "Inserted loop & scan block";

        }



        private void InsertWorkflowText(string text)

        {

            int start = WorkflowEditor.SelectionStart;

            WorkflowEditor.Text = WorkflowEditor.Text.Insert(start, text);

            WorkflowEditor.SelectionStart = start + text.Length;

            WorkflowEditor.Focus();

        }



        private static string BuildClickSnippet(string imageName)

        {

            return $"click(\"{EscapeWorkflowString(imageName)}\", region=auto, wait=1)";

        }



        private static string EscapeWorkflowString(string value)

        {

            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

        }



        private void WorkflowEditor_PreviewKeyDown(object sender, KeyEventArgs e)

        {

            if (SuggestionPopup != null && SuggestionPopup.IsOpen)

            {

                if (e.Key == Key.Down)

                {

                    int next = SuggestionList.SelectedIndex + 1;

                    if (next < SuggestionList.Items.Count)

                    {

                        SuggestionList.SelectedIndex = next;

                        SuggestionList.ScrollIntoView(SuggestionList.SelectedItem);

                    }

                    e.Handled = true;

                    return;

                }



                if (e.Key == Key.Up)

                {

                    int prev = SuggestionList.SelectedIndex - 1;

                    if (prev >= 0)

                    {

                        SuggestionList.SelectedIndex = prev;

                        SuggestionList.ScrollIntoView(SuggestionList.SelectedItem);

                    }

                    e.Handled = true;

                    return;

                }



                if (e.Key == Key.Tab || e.Key == Key.Enter)

                {

                    if (SuggestionList.SelectedItem is WorkflowImageSuggestion selected)

                    {

                        CommitSuggestion(selected);

                        e.Handled = true;

                        return;

                    }

                }



                if (e.Key == Key.Escape)

                {

                    SuggestionPopup.IsOpen = false;

                    e.Handled = true;

                    return;

                }

            }



            // Shortcut Ctrl+Alt+F or Ctrl+Shift+F -> Format code

            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 &&

                ((Keyboard.Modifiers & ModifierKeys.Alt) != 0 || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) &&

                (e.Key == Key.F || e.Key == Key.I))

            {

                FormatCurrentWorkflowScript();

                e.Handled = true;

                return;

            }



            if (e.Key == Key.Tab)

            {

                if (WorkflowEditorHelper.HandleTab(WorkflowEditor, e))

                {

                    UpdateCursorIndicator();

                    return;

                }

            }



            if (e.Key == Key.Back)

            {

                if (WorkflowEditorHelper.HandleBackspace(WorkflowEditor, e))

                {

                    UpdateCursorIndicator();

                    return;

                }

            }



            if (e.Key == Key.Enter)

            {

                if (WorkflowEditorHelper.HandleSmartIndent(WorkflowEditor, e))

                {

                    UpdateCursorIndicator();

                    return;

                }

            }

        }



        private void WorkflowFormat_Click(object sender, RoutedEventArgs e)

        {

            FormatCurrentWorkflowScript();

        }



        private void WorkflowIndent_Click(object sender, RoutedEventArgs e)

        {

            WorkflowEditorHelper.IndentCurrentLineOrSelection(WorkflowEditor);

            UpdateCursorIndicator();

        }



        private void WorkflowUnindent_Click(object sender, RoutedEventArgs e)

        {

            WorkflowEditorHelper.UnindentCurrentLineOrSelection(WorkflowEditor);

            UpdateCursorIndicator();

        }



        private void FormatCurrentWorkflowScript()

        {

            if (WorkflowEditor == null) return;

            string current = WorkflowEditor.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(current)) return;



            int caret = WorkflowEditor.SelectionStart;

            string formatted = WorkflowEditorHelper.FormatWorkflowScript(current);

            if (formatted != current)

            {

                WorkflowEditor.Text = formatted;

                WorkflowEditor.SelectionStart = Math.Min(caret, formatted.Length);

                WorkflowEditorStatus.Content = "✨ Đã căn lề tự động chuẩn 4 spaces!";

                UpdateCursorIndicator();

            }

            else

            {

                WorkflowEditorStatus.Content = "Cấu trúc lề đã chuẩn.";

            }

        }



        private void UpdateCursorIndicator()

        {

            if (WorkflowEditor == null || EditorCursorPos == null) return;

            string text = WorkflowEditor.Text ?? string.Empty;

            int caret = Math.Clamp(WorkflowEditor.SelectionStart, 0, text.Length);



            int prevNewline = caret > 0 ? text.LastIndexOf('\n', caret - 1) : -1;

            int lineStart = prevNewline >= 0 ? prevNewline + 1 : 0;

            int col = caret - lineStart;



            int lineNum = 1;

            for (int i = 0; i < lineStart; i++)

            {

                if (text[i] == '\n') lineNum++;

            }



            int nextNewline = text.IndexOf('\n', lineStart);

            int lineEnd = nextNewline >= 0 ? nextNewline : text.Length;

            string lineText = text.Substring(lineStart, lineEnd - lineStart);

            int indentSpaces = 0;

            foreach (char c in lineText)

            {

                if (c == ' ') indentSpaces++;

                else if (c == '\t') indentSpaces += 4;

                else break;

            }

            int level = indentSpaces / 4;



            EditorCursorPos.Text = $"Dòng {lineNum}, Cột {col + 1} | Cấp {level} ({indentSpaces} sp)";

        }



        private void WorkflowEditor_TextChanged(object sender, TextChangedEventArgs e)

        {

            UpdateCursorIndicator();

            if (_suppressAutoComplete)

            {

                return;

            }



            CheckAndShowAutoComplete();

        }



        private void WorkflowEditor_SelectionChanged(object sender, RoutedEventArgs e)

        {

            UpdateCursorIndicator();

            if (WorkflowEditor.SelectionLength > 0 && SuggestionPopup != null && SuggestionPopup.IsOpen)

            {

                SuggestionPopup.IsOpen = false;

            }

        }



        private void SuggestionList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)

        {

            if (SuggestionList.SelectedItem is WorkflowImageSuggestion selected)

            {

                CommitSuggestion(selected);

            }

        }



        private void CheckAndShowAutoComplete()

        {

            if (WorkflowEditor == null || SuggestionPopup == null || SuggestionList == null)

            {

                return;

            }



            string fullText = WorkflowEditor.Text ?? string.Empty;

            int caret = Math.Clamp(WorkflowEditor.SelectionStart, 0, fullText.Length);

            if (caret <= 0 || WorkflowEditor.SelectionLength > 0)

            {

                SuggestionPopup.IsOpen = false;

                return;

            }



            int prevNewline = caret > 0 ? fullText.LastIndexOf('\n', caret - 1) : -1;

            int lineStart = prevNewline >= 0 ? prevNewline + 1 : 0;

            int nextNewline = fullText.IndexOf('\n', caret);

            int lineEnd = nextNewline >= 0 ? nextNewline : fullText.Length;

            string textBeforeCaret = fullText.Substring(lineStart, caret - lineStart);



            // Bắt các lệnh thao tác ảnh: exists(, not_exists(, click(, until_click(

            var match = Regex.Match(textBeforeCaret, @"\b(?<cmd>exists|not_exists|click|until_click)\s*\(\s*""?(?<query>[^"",\)\r\n]*)$", RegexOptions.IgnoreCase);

            if (!match.Success)

            {

                SuggestionPopup.IsOpen = false;

                return;

            }



            string cmd = match.Groups["cmd"].Value;

            string query = match.Groups["query"].Value.Trim();



            string currentWorkflow = SelectedWorkflowName();

            var allImages = WorkflowEditorHelper.GetAvailableImages(currentWorkflow);

            if (allImages.Count == 0)

            {

                SuggestionPopup.IsOpen = false;

                return;

            }



            var filtered = string.IsNullOrEmpty(query)

                ? allImages

                : allImages

                    .Where(x => x.InsertName.Contains(query, StringComparison.OrdinalIgnoreCase) || x.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase))

                    .OrderBy(x => x.DisplayName.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1)

                    .ThenBy(x => x.IsActiveWorkflow ? 0 : (x.IsCommon ? 1 : 2))

                    .ThenBy(x => x.DisplayName)

                    .ToList();



            if (filtered.Count == 0)

            {

                SuggestionPopup.IsOpen = false;

                return;

            }



            string fullLine = fullText.Substring(lineStart, lineEnd - lineStart).Trim();

            bool isIf = fullLine.StartsWith("if ", StringComparison.OrdinalIgnoreCase);



            var items = filtered.Select(img => new WorkflowImageSuggestion

            {

                ImageName = img.InsertName,

                DisplayName = img.DisplayName,

                Category = img.Category,

                Command = cmd,

                SnippetPreview = BuildSnippetPreview(cmd, img.InsertName, isIf),

                Thumbnail = WorkflowEditorHelper.GetThumbnail(img.FilePath)

            }).ToList();



            SuggestionList.ItemsSource = items;

            SuggestionList.SelectedIndex = 0;



            Rect caretRect = WorkflowEditor.GetRectFromCharacterIndex(caret);

            if (!caretRect.IsEmpty)

            {

                double left = Math.Max(0, caretRect.Left);

                double top = caretRect.Bottom + 2;



                if (top + 230 > WorkflowEditor.ActualHeight && caretRect.Top > 230)

                {

                    top = Math.Max(0, caretRect.Top - 234);

                }



                SuggestionPopup.HorizontalOffset = left;

                SuggestionPopup.VerticalOffset = top;

                SuggestionPopup.IsOpen = true;

            }

            else

            {

                SuggestionPopup.IsOpen = false;

            }

        }



        private static string BuildSnippetPreview(string cmd, string imageName, bool isIf)

        {

            switch (cmd.ToLowerInvariant())

            {

                case "exists":

                    return isIf

                        ? $"exists(\"{imageName}\", region=auto):"

                        : $"exists(\"{imageName}\", region=auto)";

                case "click":

                    return $"click(\"{imageName}\", region=auto, wait=1)";

                case "until_click":

                    return $"until_click(\"{imageName}\", region=auto, wait=2)";

                default:

                    return $"{cmd}(\"{imageName}\")";

            }

        }



        private void CommitSuggestion(WorkflowImageSuggestion suggestion)

        {

            if (WorkflowEditor == null || suggestion == null)

            {

                return;

            }



            string fullText = WorkflowEditor.Text ?? string.Empty;

            int caret = Math.Clamp(WorkflowEditor.SelectionStart, 0, fullText.Length);

            int prevNewline = caret > 0 ? fullText.LastIndexOf('\n', caret - 1) : -1;

            int lineStart = prevNewline >= 0 ? prevNewline + 1 : 0;

            int nextNewline = fullText.IndexOf('\n', caret);

            int lineEnd = nextNewline >= 0 ? nextNewline : fullText.Length;

            string textBeforeCaret = fullText.Substring(lineStart, caret - lineStart);



            var match = Regex.Match(textBeforeCaret, @"\b(?<cmd>exists|click|until_click)\s*\(\s*""?(?<query>[^"",\)\r\n]*)$", RegexOptions.IgnoreCase);

            if (!match.Success)

            {

                SuggestionPopup.IsOpen = false;

                return;

            }



            int openParen = textBeforeCaret.LastIndexOf('(');

            if (openParen < 0)

            {

                return;

            }



            int replaceStart = lineStart + openParen + 1;

            int replaceEnd = caret;



            string textAfter = fullText.Substring(caret, lineEnd - caret);



            bool hasCommaAfter = textAfter.Contains(',');

            string insertText;



            if (hasCommaAfter)

            {

                // Người dùng đang sửa lại tên ảnh của lệnh đã có sẵn tham số (region, wait...)

                int quoteOrComma = textAfter.IndexOfAny(new[] { '"', ',' });

                int extra = 0;

                if (quoteOrComma >= 0)

                {

                    if (textAfter[quoteOrComma] == '"') extra = quoteOrComma + 1;

                    else extra = quoteOrComma;

                }

                replaceEnd += extra;

                insertText = $"\"{EscapeWorkflowString(suggestion.ImageName)}\"";

            }

            else

            {

                // Người dùng gõ lệnh mới hoặc viết tiếp

                int extra = 0;

                if (textAfter.StartsWith("\")")) extra = 2;

                else if (textAfter.StartsWith(")") || textAfter.StartsWith("\"")) extra = 1;

                replaceEnd += extra;



                string fullLine = fullText.Substring(lineStart, lineEnd - lineStart).Trim();

                bool isIf = fullLine.StartsWith("if ", StringComparison.OrdinalIgnoreCase);



                switch (suggestion.Command.ToLowerInvariant())

                {

                    case "exists" or "not_exists":

                        insertText = isIf

                            ? $"\"{EscapeWorkflowString(suggestion.ImageName)}\", region=auto):"

                            : $"\"{EscapeWorkflowString(suggestion.ImageName)}\", region=auto)";

                        break;

                    case "click":

                        insertText = $"\"{EscapeWorkflowString(suggestion.ImageName)}\", region=auto, wait=1)";

                        break;

                    case "until_click":

                        insertText = $"\"{EscapeWorkflowString(suggestion.ImageName)}\", region=auto, wait=2)";

                        break;

                    default:

                        insertText = $"\"{EscapeWorkflowString(suggestion.ImageName)}\", region=auto)";

                        break;

                }

            }



            _suppressAutoComplete = true;

            try

            {

                WorkflowEditor.Select(replaceStart, replaceEnd - replaceStart);

                WorkflowEditor.SelectedText = insertText;

                WorkflowEditor.SelectionLength = 0;

                WorkflowEditor.SelectionStart = replaceStart + insertText.Length;

                WorkflowEditor.Focus();

            }

            finally

            {

                _suppressAutoComplete = false;

            }



            SuggestionPopup.IsOpen = false;

            WorkflowEditorStatus.Content = "Selected " + suggestion.ImageName;

        }

// ==================== ZOOM & PAN SYSTEM ====================

        private void ViewfinderBorder_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_isFitMode)
            {
                ApplyFitZoom();
            }
        }

        private void ApplyFitZoom()
        {
            if (image.Source is not BitmapSource source) return;
            if (imageScrollViewer.ActualWidth <= 0 || imageScrollViewer.ActualHeight <= 0) return;

            double availW = Math.Max(50, imageScrollViewer.ActualWidth - 16);
            double availH = Math.Max(50, imageScrollViewer.ActualHeight - 16);

            double fitScale = Math.Min(availW / source.PixelWidth, availH / source.PixelHeight);
            fitScale = Math.Clamp(fitScale, 0.1, 2.0);

            ApplyZoom(fitScale, isFit: true);
        }

        private void ApplyZoom(double scale, bool isFit = false)
        {
            if (image.Source is not BitmapSource source) return;

            _isFitMode = isFit;
            _currentZoom = scale;

            canvasScaleTransform.ScaleX = scale;
            canvasScaleTransform.ScaleY = scale;

            if (scale >= 2.0)
            {
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            }
            else
            {
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            }

            if (_dragRectangle != null)
            {
                _dragRectangle.StrokeThickness = Math.Max(1.0, 2.0 / scale);
            }

            if (isFit)
            {
                ZoomLevelBtn.Content = $"Fit ({Math.Round(scale * 100)}%)";
            }
            else
            {
                ZoomLevelBtn.Content = $"{Math.Round(scale * 100)}%";
            }
        }

        private void ZoomIn()
        {
            double target = _currentZoom;
            foreach (var step in ZoomSteps)
            {
                if (step > target + 0.05)
                {
                    target = step;
                    break;
                }
            }

            if (target == _currentZoom && target < 8.0)
            {
                target = Math.Min(8.0, target * 1.25);
            }

            ApplyZoom(target, isFit: false);
        }

        private void ZoomOut()
        {
            double target = _currentZoom;
            for (int i = ZoomSteps.Length - 1; i >= 0; i--)
            {
                if (ZoomSteps[i] < target - 0.05)
                {
                    target = ZoomSteps[i];
                    break;
                }
            }

            if (target <= 0.25)
            {
                ApplyFitZoom();
            }
            else
            {
                ApplyZoom(target, isFit: false);
            }
        }

        private void ZoomIn_Click(object sender, RoutedEventArgs e)
        {
            ZoomIn();
        }

        private void ZoomOut_Click(object sender, RoutedEventArgs e)
        {
            ZoomOut();
        }

        private void ZoomReset_Click(object sender, RoutedEventArgs e)
        {
            if (_isFitMode)
            {
                ApplyZoom(1.0, isFit: false);
            }
            else
            {
                ApplyFitZoom();
            }
        }

        private void Zoom100_Click(object sender, RoutedEventArgs e)
        {
            ApplyZoom(1.0, isFit: false);
        }

        private void Zoom200_Click(object sender, RoutedEventArgs e)
        {
            ApplyZoom(2.0, isFit: false);
        }

        private void Zoom400_Click(object sender, RoutedEventArgs e)
        {
            ApplyZoom(4.0, isFit: false);
        }

        private void Zoom800_Click(object sender, RoutedEventArgs e)
        {
            ApplyZoom(8.0, isFit: false);
        }



        private void ImageScrollViewer_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Right)
            {
                _isPanning = true;
                _panStartMouse = e.GetPosition(imageScrollViewer);
                _panStartScroll = new Point(imageScrollViewer.HorizontalOffset, imageScrollViewer.VerticalOffset);
                imageScrollViewer.CaptureMouse();
                image.Cursor = Cursors.SizeAll;
                e.Handled = true;
            }
        }

        private void ImageScrollViewer_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isPanning)
            {
                Point current = e.GetPosition(imageScrollViewer);
                double deltaX = current.X - _panStartMouse.X;
                double deltaY = current.Y - _panStartMouse.Y;

                imageScrollViewer.ScrollToHorizontalOffset(_panStartScroll.X - deltaX);
                imageScrollViewer.ScrollToVerticalOffset(_panStartScroll.Y - deltaY);
                e.Handled = true;
            }
        }

        private void ImageScrollViewer_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isPanning && (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Right))
            {
                _isPanning = false;
                imageScrollViewer.ReleaseMouseCapture();
                image.Cursor = Cursors.Cross;
                e.Handled = true;
    }
}
        }
    }
