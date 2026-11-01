using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Hauto.Services;

namespace Hauto.Workflow
{
    internal static class WorkflowAstValidator
    {
        private static readonly HashSet<string> SupportedCommands = new(StringComparer.OrdinalIgnoreCase)
        {
            "click", "click_image",
            "until_click",
            "tap",
            "wait", "sleep", "random_wait", "rand_wait",
            "status",
            "log", "print",
            "inc", "count",
            "set_var", "var", "let",
            "swipe",
            "key", "press_key",
            "text", "input",
            "restart_app", "relaunch_app",
            "mumu_macro", "run_macro", "play_macro",
            "notify", "telegram", "discord",
            "arena_pick_opponent", "pick_arena_opponent",
            "stop", "exit"
        };

        private static readonly HashSet<string> SupportedConditions = new(StringComparer.OrdinalIgnoreCase)
        {
            "exists", "not_exists"
        };

        private static readonly Regex ValidPackageNameRegex =
            new(@"^[a-zA-Z][a-zA-Z0-9_]*(\.[a-zA-Z][a-zA-Z0-9_]*)+$", RegexOptions.Compiled);

        public static bool Validate(string scriptText, string? workflowContext, out List<string> errors)
        {
            errors = new List<string>();
            if (string.IsNullOrWhiteSpace(scriptText))
            {
                return true;
            }

            try
            {
                var parser = new PythonLikeWorkflowParser();
                var script = parser.Parse(scriptText);
                return Validate(script, workflowContext, out errors);
            }
            catch (WorkflowParseException ex)
            {
                errors.Add($"Lỗi cú pháp tại dòng {ex.LineNumber}: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                errors.Add($"Lỗi cú pháp: {ex.Message}");
                return false;
            }
        }

        public static bool Validate(WorkflowScript script, string? workflowContext, out List<string> errors)
        {
            errors = new List<string>();
            ValidateSteps(script.Steps, workflowContext, inLoopOrScan: false, inIfExists: false, errors);
            return errors.Count == 0;
        }

        private static void ValidateSteps(
            IReadOnlyList<WorkflowStep> steps,
            string? workflowContext,
            bool inLoopOrScan,
            bool inIfExists,
            List<string> errors)
        {
            foreach (var step in steps)
            {
                switch (step)
                {
                    case WorkflowCommandStep commandStep:
                        ValidateCommand(commandStep.Command, workflowContext, inIfExists, errors);
                        break;

                    case WorkflowLoopStep loopStep:
                        ValidateSteps(loopStep.Children, workflowContext, inLoopOrScan: true, inIfExists, errors);
                        break;

                    case WorkflowScanStep scanStep:
                        ValidateSteps(scanStep.Children, workflowContext, inLoopOrScan: true, inIfExists, errors);
                        break;

                    case WorkflowIfStep ifStep:
                        bool conditionIsExists = ifStep.Condition != null &&
                            ifStep.Condition.Name.Equals("exists", StringComparison.OrdinalIgnoreCase);
                        if (ifStep.Condition != null)
                        {
                            ValidateCondition(ifStep.Condition, workflowContext, errors);
                        }
                        ValidateSteps(ifStep.Children, workflowContext, inLoopOrScan, inIfExists: conditionIsExists, errors);
                        break;

                    case WorkflowBreakStep breakStep:
                        if (!inLoopOrScan)
                        {
                            errors.Add($"Dòng {breakStep.LineNumber}: Lệnh 'break' chỉ được sử dụng bên trong vòng lặp 'loop' hoặc 'scan'.");
                        }
                        break;

                    case WorkflowContinueStep continueStep:
                        if (!inLoopOrScan)
                        {
                            errors.Add($"Dòng {continueStep.LineNumber}: Lệnh 'continue' chỉ được sử dụng bên trong vòng lặp 'loop' hoặc 'scan'.");
                        }
                        break;
                }
            }
        }

        private static void ValidateCommand(
            WorkflowCommand command,
            string? workflowContext,
            bool inIfExists,
            List<string> errors)
        {
            string name = command.Name.ToLowerInvariant();
            if (!SupportedCommands.Contains(name))
            {
                errors.Add($"Dòng {command.LineNumber}: Lệnh không xác định '{command.Name}'.");
                return;
            }

            switch (name)
            {
                case "click":
                case "click_image":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu ít nhất 1 tham số tên ảnh (ví dụ: {name}(\"target\")).");
                    }
                    else
                    {
                        ValidateImageReference(command.Arguments[0].AsString(), command.LineNumber, workflowContext, errors);
                    }
                    break;

                case "until_click":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh 'until_click' yêu cầu ít nhất 1 tham số tên ảnh (ví dụ: until_click(\"target\")).");
                    }
                    else
                    {
                        ValidateImageReference(command.Arguments[0].AsString(), command.LineNumber, workflowContext, errors);
                    }
                    break;

                case "tap":
                    bool hasTapKw = command.Keywords.TryGetValue("tap", out var tapVal) && tapVal.TryAsPoint(out _);
                    if (command.Arguments.Count == 0)
                    {
                        if (!inIfExists && !hasTapKw)
                        {
                            errors.Add($"Dòng {command.LineNumber}: Lệnh 'tap()' không tham số chỉ được sử dụng bên trong khối 'if exists(...)'. Nếu đứng độc lập, cần truyền tọa độ tap(x, y).");
                        }
                    }
                    else if (command.Arguments.Count == 1)
                    {
                        if (!command.Arguments[0].TryAsPoint(out _))
                        {
                            errors.Add($"Dòng {command.LineNumber}: Lệnh 'tap' với 1 tham số yêu cầu dạng điểm (x, y), ví dụ: tap((100, 200)).");
                        }
                    }
                    else if (command.Arguments.Count >= 2)
                    {
                        if (command.Arguments[0].Kind != WorkflowValueKind.Number || command.Arguments[1].Kind != WorkflowValueKind.Number)
                        {
                            errors.Add($"Dòng {command.LineNumber}: Tọa độ của lệnh 'tap(x, y)' phải là số.");
                        }
                    }
                    break;

                case "wait":
                case "sleep":
                case "random_wait":
                case "rand_wait":
                    if (command.Arguments.Count >= 1 && command.Arguments[0].Kind != WorkflowValueKind.Number)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Thời gian chờ của lệnh '{name}' phải là số.");
                    }
                    break;

                case "status":
                case "log":
                case "print":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu 1 chuỗi thông điệp.");
                    }
                    break;

                case "inc":
                case "count":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu tên biến (ví dụ: {name}(\"counter\")).");
                    }
                    break;

                case "set_var":
                case "var":
                case "let":
                    if (command.Arguments.Count < 2)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu tên biến và giá trị (ví dụ: {name}(\"counter\", 0)).");
                    }
                    break;

                case "swipe":
                    if (command.Arguments.Count != 4 && command.Arguments.Count != 2)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh 'swipe' yêu cầu 4 tọa độ (x1, y1, x2, y2) hoặc 2 điểm ((x1,y1), (x2,y2)).");
                    }
                    break;

                case "key":
                case "press_key":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu tên phím hoặc mã phím (ví dụ: key(\"back\")).");
                    }
                    break;

                case "text":
                case "input":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu chuỗi văn bản cần nhập.");
                    }
                    break;

                case "restart_app":
                case "relaunch_app":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu package name (ví dụ: {name}(\"com.example.app\")).");
                    }
                    else
                    {
                        string pkg = command.Arguments[0].AsString().Trim();
                        if (!ValidPackageNameRegex.IsMatch(pkg))
                        {
                            errors.Add($"Dòng {command.LineNumber}: Package name không hợp lệ '{pkg}'. Phải có định dạng 'com.example.app'.");
                        }
                    }
                    break;

                case "mumu_macro":
                case "run_macro":
                case "play_macro":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu tên macro.");
                    }
                    break;

                case "notify":
                case "telegram":
                case "discord":
                    if (command.Arguments.Count < 1)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Lệnh '{name}' yêu cầu nội dung thông báo.");
                    }
                    break;

                case "arena_pick_opponent":
                case "pick_arena_opponent":
                    if (command.Arguments.Count > 0 &&
                        command.Arguments[0].Kind != WorkflowValueKind.String &&
                        command.Arguments[0].Kind != WorkflowValueKind.Identifier)
                    {
                        errors.Add($"Dòng {command.LineNumber}: Tham số đầu tiên của lệnh '{name}' (nếu có) phải là chuỗi chiến lược (ví dụ: {name}(\"weakest\")).");
                    }
                    break;
            }
        }

        private static void ValidateCondition(WorkflowCommand condition, string? workflowContext, List<string> errors)
        {
            if (!SupportedConditions.Contains(condition.Name))
            {
                errors.Add($"Dòng {condition.LineNumber}: Điều kiện không hợp lệ '{condition.Name}'. Chỉ hỗ trợ 'exists' và 'not_exists'.");
                return;
            }

            if (condition.Arguments.Count < 1)
            {
                errors.Add($"Dòng {condition.LineNumber}: Điều kiện '{condition.Name}' yêu cầu tên ảnh kiểm tra.");
                return;
            }

            ValidateImageReference(condition.Arguments[0].AsString(), condition.LineNumber, workflowContext, errors);
        }

        private static void ValidateImageReference(string imageName, int lineNumber, string? workflowContext, List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(imageName))
            {
                errors.Add($"Dòng {lineNumber}: Tên ảnh không được để trống.");
                return;
            }

            if (!string.IsNullOrEmpty(workflowContext))
            {
                string? path = ImageMatchingService.ResolveImagePath(imageName, workflowContext);
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    errors.Add($"Dòng {lineNumber}: Không tìm thấy ảnh mẫu '{imageName}' cho workflow '{workflowContext}'.");
                }
            }
        }
    }
}
