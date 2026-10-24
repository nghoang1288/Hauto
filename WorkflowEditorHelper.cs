using System;

using System.Collections.Generic;

using System.IO;

using System.Linq;

using System.Text.RegularExpressions;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Input;

using System.Windows.Media.Imaging;



namespace Hauto

{

    public class WorkflowImageSuggestion

    {

        public string ImageName { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        public string Category { get; set; } = string.Empty;

        public string Command { get; set; } = string.Empty;

        public string SnippetPreview { get; set; } = string.Empty;

        public BitmapImage? Thumbnail { get; set; }

    }



    public static class WorkflowEditorHelper

    {

        private static readonly Dictionary<string, BitmapImage> _thumbnailCache = new(StringComparer.OrdinalIgnoreCase);

        private static readonly object _cacheLock = new();



        /// <summary>

        /// Kiểm tra cú pháp script DSL trước khi lưu file.

        /// Trả về false kèm thông báo lỗi và số dòng nếu script sai cú pháp.

        /// </summary>

        public static bool ValidateSyntax(string script, out string errorMessage)

        {

            if (string.IsNullOrWhiteSpace(script))

            {

                errorMessage = string.Empty;

                return true;

            }



            try

            {

                var parser = new Hauto.Workflow.PythonLikeWorkflowParser();

                var result = parser.Parse(script);

                errorMessage = string.Empty;

                return true;

            }

            catch (Hauto.Workflow.WorkflowParseException ex)

            {

                errorMessage = $"Lỗi cú pháp tại dòng {ex.LineNumber}: {ex.Message}";

                return false;

            }

            catch (Exception ex)

            {

                errorMessage = $"Lỗi cú pháp: {ex.Message}";

                return false;

            }

        }



        /// <summary>

        /// Đảm bảo tất cả các thư mục ảnh theo workflow và Common/ luôn tồn tại trong Images/

        /// </summary>

        public static void EnsureWorkflowImageDirectories(IEnumerable<string>? workflowNames = null)

        {

            string[] candidateRoots = {

                Path.Combine(AppContext.BaseDirectory, "Images"),

                Path.Combine(Directory.GetCurrentDirectory(), "Images")

            };



            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Common", "Skip", "Arena" };

            if (workflowNames != null)

            {

                foreach (var name in workflowNames)

                {

                    if (!string.IsNullOrWhiteSpace(name))

                    {

                        folders.Add(name.Trim());

                    }

                }

            }



            foreach (var root in candidateRoots)

            {

                try

                {

                    Directory.CreateDirectory(root);

                    foreach (var folder in folders)

                    {

                        string targetDir = Path.Combine(root, folder);

                        Directory.CreateDirectory(targetDir);



                        // Di chuyển/sao chép ảnh skip.png cũ vào thư mục Images/Skip/ nếu chưa có

                        if (string.Equals(folder, "Skip", StringComparison.OrdinalIgnoreCase))

                        {

                            string rootSkip = Path.Combine(root, "skip.png");

                            string folderSkip = Path.Combine(targetDir, "skip.png");

                            if (File.Exists(rootSkip) && !File.Exists(folderSkip))

                            {

                                try { File.Copy(rootSkip, folderSkip, true); } catch { }

                            }

                        }

                    }

                }

                catch

                {

                }

            }

        }



        /// <summary>

        /// Xử lý phím Enter thông minh:

        /// 1. Ấn Enter 1 lần: xuống dòng cùng cấp thụt dòng (cộng thêm 4 khoảng trắng nếu dòng kết thúc bằng ':').

        /// 2. Ấn Enter 2 lần (khi dòng hiện tại chỉ có khoảng trắng): xóa khoảng trắng và trở về đầu dòng (cột 0).

        /// </summary>

        public static bool HandleSmartIndent(TextBox textBox, KeyEventArgs e)

        {

            if (e.Key != Key.Enter)

            {

                return false;

            }



            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift)) != 0)

            {

                return false;

            }



            string fullText = textBox.Text ?? string.Empty;

            int caret = Math.Clamp(textBox.SelectionStart, 0, fullText.Length);



            // Xác định vị trí bắt đầu và kết thúc của dòng hiện tại dựa trên chuỗi văn bản

            int prevNewline = caret > 0 ? fullText.LastIndexOf('\n', caret - 1) : -1;

            int lineStart = prevNewline >= 0 ? prevNewline + 1 : 0;



            int nextNewline = fullText.IndexOf('\n', caret);

            int lineEnd = nextNewline >= 0 ? nextNewline : fullText.Length;



            string rawLine = fullText.Substring(lineStart, lineEnd - lineStart);

            string lineContent = rawLine.TrimEnd('\r', '\n');



            // Nếu dòng hiện tại chỉ chứa khoảng trắng/tab và người dùng ấn Enter lần 2:

            // -> Xóa các khoảng trắng trên dòng đó, đưa con trỏ về ngay đầu dòng (cột 0).

            if (lineContent.Length > 0 && string.IsNullOrWhiteSpace(lineContent))

            {

                textBox.Select(lineStart, lineContent.Length);

                textBox.SelectedText = string.Empty;

                textBox.SelectionLength = 0;

                textBox.SelectionStart = lineStart;

                e.Handled = true;

                return true;

            }



            // Dòng có nội dung hoặc dòng hoàn toàn rỗng: tính độ thụt dòng

            int colInLine = Math.Max(0, caret - lineStart);

            string textBeforeCaretOnLine = colInLine <= lineContent.Length

                ? lineContent.Substring(0, colInLine)

                : lineContent;



            var indentMatch = Regex.Match(lineContent, @"^\s*");

            string indent;

            if (colInLine <= indentMatch.Length)

            {

                indent = textBeforeCaretOnLine;

            }

            else

            {

                indent = indentMatch.Value;

            }



            // Nếu phần trước con trỏ kết thúc bằng dấu ':', tăng thụt lề 1 cấp (4 khoảng trắng)

            string trimmedBefore = textBeforeCaretOnLine.TrimEnd();

            if (trimmedBefore.EndsWith(':'))

            {

                indent += "    ";

            }



            string insertText = Environment.NewLine + indent;

            int selStart = textBox.SelectionStart;

            textBox.SelectedText = insertText;

            textBox.SelectionLength = 0;

            textBox.SelectionStart = selStart + insertText.Length;



            try

            {

                int newLineIndex = textBox.GetLineIndexFromCharacterIndex(textBox.SelectionStart);

                if (newLineIndex >= 0)

                {

                    textBox.ScrollToLine(newLineIndex);

                }

            }

            catch

            {

            }



            e.Handled = true;

            return true;

        }



        /// <summary>

        /// Xử lý phím Tab và Shift+Tab thông minh:

        /// - Khi bôi đen khối nhiều dòng: Tab thụt lề 4 spaces, Shift+Tab lùi lề 4 spaces cho TẤT CẢ các dòng được chọn.

        /// - Khi con trỏ đơn: Shift+Tab lùi lề dòng hiện tại 4 spaces; Tab nhảy tới cữ tab 4 spaces tiếp theo (không chèn ký tự '\t' gây lệch).

        /// </summary>

        public static bool HandleTab(TextBox textBox, KeyEventArgs e)

        {

            if (e.Key != Key.Tab)

            {

                return false;

            }



            bool isShift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

            string text = textBox.Text ?? string.Empty;

            int selStart = textBox.SelectionStart;

            int selLength = textBox.SelectionLength;



            // Khối nhiều dòng được bôi đen -> Thụt / lùi lề đồng loạt

            if (selLength > 0 && text.Substring(selStart, selLength).Contains('\n'))

            {

                int firstNewlineBefore = selStart > 0 ? text.LastIndexOf('\n', selStart - 1) : -1;

                int blockStart = firstNewlineBefore >= 0 ? firstNewlineBefore + 1 : 0;



                int selEnd = selStart + selLength;

                int nextNewlineAfter = text.IndexOf('\n', selEnd);

                int blockEnd = nextNewlineAfter >= 0 ? nextNewlineAfter : text.Length;



                string blockText = text.Substring(blockStart, blockEnd - blockStart);

                var rawLines = blockText.Split('\n');

                var modifiedLines = new List<string>();

                int charsAddedTotal = 0;

                int firstLineDelta = 0;



                for (int i = 0; i < rawLines.Length; i++)

                {

                    string line = rawLines[i];

                    string lineWithoutCR = line.TrimEnd('\r');

                    bool hasCR = line.EndsWith('\r');



                    if (!isShift)

                    {

                        if (!string.IsNullOrEmpty(lineWithoutCR))

                        {

                            modifiedLines.Add("    " + lineWithoutCR + (hasCR ? "\r" : ""));

                            charsAddedTotal += 4;

                            if (i == 0) firstLineDelta = 4;

                        }

                        else

                        {

                            modifiedLines.Add(line);

                        }

                    }

                    else

                    {

                        int spacesToRemove = 0;

                        for (int s = 0; s < Math.Min(4, lineWithoutCR.Length); s++)

                        {

                            if (lineWithoutCR[s] == ' ') spacesToRemove++;

                            else if (lineWithoutCR[s] == '\t') { spacesToRemove = 1; break; }

                            else break;

                        }



                        if (spacesToRemove > 0)

                        {

                            modifiedLines.Add(lineWithoutCR.Substring(spacesToRemove) + (hasCR ? "\r" : ""));

                            charsAddedTotal -= spacesToRemove;

                            if (i == 0) firstLineDelta = -spacesToRemove;

                        }

                        else

                        {

                            modifiedLines.Add(line);

                        }

                    }

                }



                string newBlockText = string.Join('\n', modifiedLines);

                textBox.Select(blockStart, blockEnd - blockStart);

                textBox.SelectedText = newBlockText;



                int newSelStart = Math.Max(0, selStart + firstLineDelta);

                int newSelLength = Math.Max(0, selLength + (charsAddedTotal - firstLineDelta));

                textBox.Select(newSelStart, newSelLength);



                e.Handled = true;

                return true;

            }



            // Shift+Tab trên 1 dòng đơn -> Lùi lề dòng hiện tại tối đa 4 spaces

            if (isShift)

            {

                UnindentCurrentLine(textBox);

                e.Handled = true;

                return true;

            }



            // Tab trên con trỏ đơn -> Chèn khoảng trắng đến mốc 4 spaces gần nhất (0, 4, 8, 12...)

            int lineBegin = selStart > 0 ? text.LastIndexOf('\n', selStart - 1) : -1;

            int curCol = lineBegin >= 0 ? selStart - (lineBegin + 1) : selStart;

            int spacesNeeded = 4 - (curCol % 4);

            if (spacesNeeded <= 0) spacesNeeded = 4;



            string spaces = new string(' ', spacesNeeded);

            textBox.SelectedText = spaces;

            textBox.SelectionLength = 0;

            textBox.SelectionStart = selStart + spacesNeeded;



            e.Handled = true;

            return true;

        }



        public static void IndentCurrentLineOrSelection(TextBox textBox)

        {

            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(textBox) ?? null!, 0, Key.Tab);

            HandleTab(textBox, e);

        }



        public static void UnindentCurrentLineOrSelection(TextBox textBox)

        {

            string text = textBox.Text ?? string.Empty;

            int selStart = textBox.SelectionStart;

            int selLength = textBox.SelectionLength;



            if (selLength > 0 && text.Substring(selStart, selLength).Contains('\n'))

            {

                var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(textBox) ?? null!, 0, Key.Tab);

                // Simulate shift

                int firstNewlineBefore = selStart > 0 ? text.LastIndexOf('\n', selStart - 1) : -1;

                int blockStart = firstNewlineBefore >= 0 ? firstNewlineBefore + 1 : 0;

                int selEnd = selStart + selLength;

                int nextNewlineAfter = text.IndexOf('\n', selEnd);

                int blockEnd = nextNewlineAfter >= 0 ? nextNewlineAfter : text.Length;



                string blockText = text.Substring(blockStart, blockEnd - blockStart);

                var rawLines = blockText.Split('\n');

                var modifiedLines = new List<string>();

                int charsAddedTotal = 0;

                int firstLineDelta = 0;



                for (int i = 0; i < rawLines.Length; i++)

                {

                    string line = rawLines[i];

                    string lineWithoutCR = line.TrimEnd('\r');

                    bool hasCR = line.EndsWith('\r');



                    int spacesToRemove = 0;

                    for (int s = 0; s < Math.Min(4, lineWithoutCR.Length); s++)

                    {

                        if (lineWithoutCR[s] == ' ') spacesToRemove++;

                        else if (lineWithoutCR[s] == '\t') { spacesToRemove = 1; break; }

                        else break;

                    }



                    if (spacesToRemove > 0)

                    {

                        modifiedLines.Add(lineWithoutCR.Substring(spacesToRemove) + (hasCR ? "\r" : ""));

                        charsAddedTotal -= spacesToRemove;

                        if (i == 0) firstLineDelta = -spacesToRemove;

                    }

                    else

                    {

                        modifiedLines.Add(line);

                    }

                }



                string newBlockText = string.Join('\n', modifiedLines);

                textBox.Select(blockStart, blockEnd - blockStart);

                textBox.SelectedText = newBlockText;

                int newSelStart = Math.Max(0, selStart + firstLineDelta);

                int newSelLength = Math.Max(0, selLength + (charsAddedTotal - firstLineDelta));

                textBox.Select(newSelStart, newSelLength);

                return;

            }



            UnindentCurrentLine(textBox);

        }



        private static void UnindentCurrentLine(TextBox textBox)

        {

            string text = textBox.Text ?? string.Empty;

            int caret = textBox.SelectionStart;

            int prevNewline = caret > 0 ? text.LastIndexOf('\n', caret - 1) : -1;

            int lineStart = prevNewline >= 0 ? prevNewline + 1 : 0;



            int spacesToRemove = 0;

            for (int s = 0; s < 4 && (lineStart + s) < text.Length; s++)

            {

                if (text[lineStart + s] == ' ') spacesToRemove++;

                else if (text[lineStart + s] == '\t') { spacesToRemove = 1; break; }

                else break;

            }



            if (spacesToRemove > 0)

            {

                textBox.Select(lineStart, spacesToRemove);

                textBox.SelectedText = string.Empty;

                textBox.SelectionLength = 0;

                textBox.SelectionStart = Math.Max(lineStart, caret - spacesToRemove);

            }

        }



        /// <summary>

        /// Xử lý phím Backspace thông minh:

        /// Khi con trỏ đứng ở phần khoảng trắng thụt lề đầu dòng, Backspace xóa 1 lần 4 spaces (về cữ tab trước đó).

        /// </summary>

        public static bool HandleBackspace(TextBox textBox, KeyEventArgs e)

        {

            if (e.Key != Key.Back)

            {

                return false;

            }



            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift)) != 0)

            {

                return false;

            }



            if (textBox.SelectionLength > 0)

            {

                return false;

            }



            string text = textBox.Text ?? string.Empty;

            int caret = textBox.SelectionStart;

            if (caret <= 0)

            {

                return false;

            }



            int prevNewline = text.LastIndexOf('\n', caret - 1);

            int lineStart = prevNewline >= 0 ? prevNewline + 1 : 0;

            int col = caret - lineStart;

            if (col <= 0)

            {

                return false;

            }



            string prefix = text.Substring(lineStart, col);

            if (prefix.Length > 0 && string.IsNullOrWhiteSpace(prefix))

            {

                int spacesToDelete = col % 4;

                if (spacesToDelete == 0)

                {

                    spacesToDelete = 4;

                }

                spacesToDelete = Math.Min(spacesToDelete, col);



                textBox.Select(caret - spacesToDelete, spacesToDelete);

                textBox.SelectedText = string.Empty;

                textBox.SelectionLength = 0;

                textBox.SelectionStart = caret - spacesToDelete;



                e.Handled = true;

                return true;

            }



            return false;

        }



        /// <summary>

        /// Tự động căn lề (Auto-Format) toàn bộ kịch bản DSL theo đúng chuẩn 4 khoảng trắng cho mỗi cấp khối lồng nhau.

        /// Chuyển đổi mọi tab, khoảng trắng 1-2-3 space lộn xộn thành cấu trúc 4-space chuẩn mực.

        /// </summary>

        public static string FormatWorkflowScript(string script)

        {

            if (string.IsNullOrWhiteSpace(script))

            {

                return script ?? string.Empty;

            }



            var rawLines = script.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            var formattedLines = new List<string>();



            // Stack lưu (raw_indent, target_indent)

            var indentStack = new List<(int RawIndent, int TargetIndent)> { (0, 0) };

            bool prevEndedWithColon = false;



            foreach (var line in rawLines)

            {

                string stripped = line.Trim();

                if (string.IsNullOrEmpty(stripped))

                {

                    formattedLines.Add(string.Empty);

                    continue;

                }



                if (stripped.StartsWith("#"))

                {

                    formattedLines.Add(new string(' ', indentStack[^1].TargetIndent) + stripped);

                    continue;

                }



                int rawIndent = 0;

                foreach (char ch in line)

                {

                    if (ch == ' ') rawIndent++;

                    else if (ch == '\t') rawIndent += 4;

                    else break;

                }



                bool isColon = stripped.EndsWith(":");



                if (prevEndedWithColon)

                {

                    int newTarget = indentStack[^1].TargetIndent + 4;

                    indentStack.Add((rawIndent, newTarget));

                }

                else

                {

                    while (indentStack.Count > 1 && rawIndent < indentStack[^1].RawIndent)

                    {

                        indentStack.RemoveAt(indentStack.Count - 1);

                    }

                }



                int currentIndent = indentStack[^1].TargetIndent;

                formattedLines.Add(new string(' ', currentIndent) + stripped);

                prevEndedWithColon = isColon;

            }



            return string.Join(Environment.NewLine, formattedLines);

        }



        public class AvailableImageItem

        {

            public string InsertName { get; set; } = string.Empty;

            public string DisplayName { get; set; } = string.Empty;

            public string Category { get; set; } = string.Empty;

            public string FilePath { get; set; } = string.Empty;

            public bool IsActiveWorkflow { get; set; }

            public bool IsCommon { get; set; }

        }



        /// <summary>

        /// Quét tất cả các file ảnh .png trong Images/ và các thư mục con theo workflow.

        /// Sắp xếp ưu tiên: Workflow đang chọn -> Common -> Root -> Các workflow khác.

        /// </summary>

        public static List<AvailableImageItem> GetAvailableImages(string? activeWorkflow = null)

        {

            EnsureWorkflowImageDirectories();



            var list = new List<AvailableImageItem>();

            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);



            string[] candidateDirs = {

                Path.Combine(AppContext.BaseDirectory, "Images"),

                Path.Combine(Directory.GetCurrentDirectory(), "Images")

            };



            foreach (var root in candidateDirs)

            {

                if (!Directory.Exists(root)) continue;



                try

                {

                    var files = Directory.GetFiles(root, "*.png", SearchOption.AllDirectories);

                    foreach (var file in files)

                    {

                        string fullPath = Path.GetFullPath(file);

                        if (!seenPaths.Add(fullPath)) continue;



                        string fileNameWithoutExt = Path.GetFileNameWithoutExtension(file);

                        string relative = Path.GetRelativePath(root, file);

                        string? folder = Path.GetDirectoryName(relative);

                        if (string.IsNullOrWhiteSpace(folder) || folder == ".")

                        {

                            folder = "Root";

                        }



                        bool isActive = !string.IsNullOrWhiteSpace(activeWorkflow) &&

                                        string.Equals(folder, activeWorkflow.Trim(), StringComparison.OrdinalIgnoreCase);

                        bool isCommon = string.Equals(folder, "Common", StringComparison.OrdinalIgnoreCase);



                        // InsertName: nếu nằm trong workflow hiện tại hoặc Common hoặc Root thì chỉ cần tên ảnh!

                        // Nếu là ảnh của workflow khác, chèn "Folder/Tên_Ảnh"

                        string insertName = (isActive || isCommon || folder == "Root")

                            ? fileNameWithoutExt

                            : $"{folder}/{fileNameWithoutExt}";



                        list.Add(new AvailableImageItem

                        {

                            InsertName = insertName,

                            DisplayName = fileNameWithoutExt,

                            Category = folder,

                            FilePath = fullPath,

                            IsActiveWorkflow = isActive,

                            IsCommon = isCommon

                        });

                    }

                }

                catch

                {

                }

            }



            return list

                .OrderBy(x => x.IsActiveWorkflow ? 0 : (x.IsCommon ? 1 : (x.Category == "Root" ? 2 : 3)))

                .ThenBy(x => x.Category)

                .ThenBy(x => x.DisplayName)

                .ToList();

        }



        /// <summary>

        /// Quét tất cả các file ảnh .png sẵn có trong thư mục Images/

        /// </summary>

        public static List<string> GetAvailableImageNames(string? activeWorkflow = null)

        {

            return GetAvailableImages(activeWorkflow).Select(x => x.InsertName).ToList();

        }



        /// <summary>

        /// Lấy hoặc tạo thumbnail nhỏ hiển thị trên popup gợi ý

        /// </summary>

        public static BitmapImage? GetThumbnail(string imageIdentifier)

        {

            if (string.IsNullOrWhiteSpace(imageIdentifier)) return null;



            lock (_cacheLock)

            {

                if (_thumbnailCache.TryGetValue(imageIdentifier, out var cached))

                {

                    return cached;

                }



                // Nếu là file path đầy đủ

                if (File.Exists(imageIdentifier))

                {

                    var thumb = LoadThumbnailFromFile(imageIdentifier);

                    if (thumb != null)

                    {

                        _thumbnailCache[imageIdentifier] = thumb;

                        return thumb;

                    }

                }



                string[] candidateDirs = {

                    Path.Combine(AppContext.BaseDirectory, "Images"),

                    Path.Combine(Directory.GetCurrentDirectory(), "Images")

                };



                string clean = imageIdentifier.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);

                if (!clean.EndsWith(".png", StringComparison.OrdinalIgnoreCase))

                {

                    clean += ".png";

                }



                foreach (var dir in candidateDirs)

                {

                    if (!Directory.Exists(dir)) continue;



                    string direct = Path.Combine(dir, clean);

                    if (File.Exists(direct))

                    {

                        var thumb = LoadThumbnailFromFile(direct);

                        if (thumb != null)

                        {

                            _thumbnailCache[imageIdentifier] = thumb;

                            return thumb;

                        }

                    }



                    // Tìm kiếm trong các thư mục con

                    string fileName = Path.GetFileName(clean);

                    try

                    {

                        var matched = Directory.GetFiles(dir, fileName, SearchOption.AllDirectories).FirstOrDefault();

                        if (matched != null)

                        {

                            var thumb = LoadThumbnailFromFile(matched);

                            if (thumb != null)

                            {

                                _thumbnailCache[imageIdentifier] = thumb;

                                return thumb;

                            }

                        }

                    }

                    catch

                    {

                    }

                }



                return null;

            }

        }



        public static void InvalidateThumbnail(string imageName)

        {

            lock (_cacheLock)

            {

                _thumbnailCache.Remove(imageName);

                var toRemove = _thumbnailCache.Keys.Where(k => k.Contains(imageName, StringComparison.OrdinalIgnoreCase)).ToList();

                foreach (var k in toRemove) _thumbnailCache.Remove(k);

            }

        }



        private static BitmapImage? LoadThumbnailFromFile(string filePath)

        {

            try

            {

                if (!File.Exists(filePath)) return null;



                var bmp = new BitmapImage();

                bmp.BeginInit();

                bmp.UriSource = new Uri(filePath, UriKind.Absolute);

                bmp.DecodePixelWidth = 48;

                bmp.CacheOption = BitmapCacheOption.OnLoad;

                bmp.EndInit();

                bmp.Freeze();

                return bmp;

            }

            catch

            {

                return null;

            }

        }

    }

}

