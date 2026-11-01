using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace Hauto.Workflow
{
    internal sealed class PythonLikeWorkflowParser
    {
        public WorkflowScript Parse(string script)
        {
            var lines = ReadLines(script ?? string.Empty);
            int index = 0;
            var steps = ParseBlock(lines, ref index, 0);
            return new WorkflowScript(steps);
        }

        private static List<WorkflowSourceLine> ReadLines(string script)
        {
            var result = new List<WorkflowSourceLine>();
            var rawLines = script.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            for (int i = 0; i < rawLines.Length; i++)
            {
                string line = StripComment(rawLines[i]).TrimEnd();
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                int indent = 0;
                foreach (char c in line)
                {
                    if (c == ' ')
                    {
                        indent++;
                        continue;
                    }

                    if (c == '\t')
                    {
                        indent += 4;
                        continue;
                    }

                    break;
                }

                result.Add(new WorkflowSourceLine(i + 1, indent, line.TrimStart()));
            }

            return result;
        }

        private static string StripComment(string line)
        {
            char quote = '\0';
            bool escaped = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (escaped)
                {
                    escaped = false;
                    continue;
                }

                if (c == '\\')
                {
                    escaped = true;
                    continue;
                }

                if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    quote = c;
                    continue;
                }

                if (c == '#')
                {
                    return line[..i];
                }
            }

            return line;
        }

        private static IReadOnlyList<WorkflowStep> ParseBlock(
            IReadOnlyList<WorkflowSourceLine> lines,
            ref int index,
            int indent)
        {
            var steps = new List<WorkflowStep>();

            while (index < lines.Count)
            {
                var line = lines[index];
                if (line.Indent < indent)
                {
                    break;
                }

                if (line.Indent > indent)
                {
                    throw new WorkflowParseException(line.LineNumber, "Unexpected indentation.");
                }

                string text = line.Text;
                if (IsLoopHeader(text, out int maxIterations))
                {
                    index++;
                    steps.Add(new WorkflowLoopStep(line.LineNumber, ParseChildBlock(lines, ref index, line), maxIterations));
                    continue;
                }

                if (IsScanHeader(text))
                {
                    index++;
                    steps.Add(new WorkflowScanStep(line.LineNumber, ParseChildBlock(lines, ref index, line)));
                    continue;
                }

                if (IsIfHeader(text))
                {
                    string expr = text[3..^1].Trim();
                    bool isNot = false;
                    if (expr.StartsWith("not ", StringComparison.OrdinalIgnoreCase))
                    {
                        isNot = true;
                        expr = expr[4..].Trim();
                    }

                    var condition = ParseCall(expr, line.LineNumber);
                    if (isNot || string.Equals(condition.Name, "not_exists", StringComparison.OrdinalIgnoreCase))
                    {
                        condition = new WorkflowCommand(condition.LineNumber, "not_exists", condition.Arguments, condition.Keywords);
                    }
                    else if (!string.Equals(condition.Name, "exists", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new WorkflowParseException(line.LineNumber, "Only if exists(...) and if not_exists(...) are supported.");
                    }

                    index++;
                    steps.Add(new WorkflowIfStep(line.LineNumber, condition, ParseChildBlock(lines, ref index, line)));
                    continue;
                }

                if (string.Equals(text, "break", StringComparison.OrdinalIgnoreCase))
                {
                    steps.Add(new WorkflowBreakStep(line.LineNumber));
                    index++;
                    continue;
                }

                if (string.Equals(text, "continue", StringComparison.OrdinalIgnoreCase))
                {
                    steps.Add(new WorkflowContinueStep(line.LineNumber));
                    index++;
                    continue;
                }

                steps.Add(new WorkflowCommandStep(line.LineNumber, ParseCall(text, line.LineNumber)));
                index++;
            }

            return steps;
        }

        private static IReadOnlyList<WorkflowStep> ParseChildBlock(
            IReadOnlyList<WorkflowSourceLine> lines,
            ref int index,
            WorkflowSourceLine parent)
        {
            if (index >= lines.Count || lines[index].Indent <= parent.Indent)
            {
                throw new WorkflowParseException(parent.LineNumber, "Expected an indented block.");
            }

            return ParseBlock(lines, ref index, lines[index].Indent);
        }

        private static bool IsLoopHeader(string text, out int maxIterations)
        {
            maxIterations = 0;
            if (string.Equals(text, "loop:", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(text, "while True:", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(text, "while true:", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (text.EndsWith(":", StringComparison.Ordinal))
            {
                string inner = text[..^1].Trim();
                if ((inner.StartsWith("loop(", StringComparison.OrdinalIgnoreCase) ||
                     inner.StartsWith("repeat(", StringComparison.OrdinalIgnoreCase)) &&
                    inner.EndsWith(")", StringComparison.Ordinal))
                {
                    int openParen = inner.IndexOf('(');
                    string argStr = inner.Substring(openParen + 1, inner.Length - openParen - 2).Trim();
                    if (argStr.StartsWith("count=", StringComparison.OrdinalIgnoreCase))
                    {
                        argStr = argStr.Substring(6).Trim();
                    }
                    if (int.TryParse(argStr, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int count) && count > 0)
                    {
                        maxIterations = count;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsScanHeader(string text)
        {
            return string.Equals(text, "scan:", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsIfHeader(string text)
        {
            return text.StartsWith("if ", StringComparison.OrdinalIgnoreCase) && text.EndsWith(":", StringComparison.Ordinal);
        }

        private static WorkflowCommand ParseCall(string text, int lineNumber)
        {
            int openParen = text.IndexOf('(');
            int closeParen = text.LastIndexOf(')');
            if (openParen <= 0 || closeParen != text.Length - 1)
            {
                throw new WorkflowParseException(lineNumber, "Expected function call syntax, e.g. click(\"skip\").");
            }

            string name = text[..openParen].Trim();
            if (!IsIdentifier(name))
            {
                throw new WorkflowParseException(lineNumber, "Invalid function name.");
            }

            var args = new List<WorkflowValue>();
            var keywords = new Dictionary<string, WorkflowValue>(StringComparer.OrdinalIgnoreCase);
            string argumentsText = text[(openParen + 1)..closeParen].Trim();
            if (!string.IsNullOrEmpty(argumentsText))
            {
                foreach (string argument in SplitTopLevel(argumentsText))
                {
                    int equals = FindTopLevelEquals(argument);
                    if (equals > 0)
                    {
                        string key = argument[..equals].Trim();
                        if (!IsIdentifier(key))
                        {
                            throw new WorkflowParseException(lineNumber, "Invalid keyword argument name.");
                        }

                        keywords[key] = ParseValue(argument[(equals + 1)..].Trim(), lineNumber);
                    }
                    else
                    {
                        args.Add(ParseValue(argument.Trim(), lineNumber));
                    }
                }
            }

            return new WorkflowCommand(lineNumber, name, args, keywords);
        }

        private static IReadOnlyList<string> SplitTopLevel(string text)
        {
            var parts = new List<string>();
            int start = 0;
            int depth = 0;
            char quote = '\0';
            bool escaped = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (escaped)
                {
                    escaped = false;
                    continue;
                }

                if (c == '\\')
                {
                    escaped = true;
                    continue;
                }

                if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    quote = c;
                    continue;
                }

                if (c == '(')
                {
                    depth++;
                    continue;
                }

                if (c == ')')
                {
                    depth--;
                    continue;
                }

                if (c == ',' && depth == 0)
                {
                    parts.Add(text[start..i]);
                    start = i + 1;
                }
            }

            parts.Add(text[start..]);
            return parts.Where(part => !string.IsNullOrWhiteSpace(part)).ToArray();
        }

        private static int FindTopLevelEquals(string text)
        {
            int depth = 0;
            char quote = '\0';
            bool escaped = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (escaped)
                {
                    escaped = false;
                    continue;
                }

                if (c == '\\')
                {
                    escaped = true;
                    continue;
                }

                if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    quote = c;
                    continue;
                }

                if (c == '(')
                {
                    depth++;
                    continue;
                }

                if (c == ')')
                {
                    depth--;
                    continue;
                }

                if (c == '=' && depth == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        private static WorkflowValue ParseValue(string text, int lineNumber)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new WorkflowParseException(lineNumber, "Missing argument value.");
            }

            if (text.Length >= 2 && ((text[0] == '"' && text[^1] == '"') || (text[0] == '\'' && text[^1] == '\'')))
            {
                return WorkflowValue.String(Unescape(text[1..^1]));
            }

            if (text.Length >= 2 && text[0] == '(' && text[^1] == ')')
            {
                var values = SplitTopLevel(text[1..^1])
                    .Select(part => ParseValue(part.Trim(), lineNumber))
                    .ToArray();
                return WorkflowValue.Tuple(values);
            }

            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            {
                return WorkflowValue.Numeric(number);
            }

            if (!IsIdentifier(text))
            {
                throw new WorkflowParseException(lineNumber, "Invalid argument value.");
            }

            return WorkflowValue.Identifier(text);
        }

        private static string Unescape(string value)
        {
            return value
                .Replace("\\\"", "\"")
                .Replace("\\'", "'")
                .Replace("\\\\", "\\");
        }

        private static bool IsIdentifier(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            if (!char.IsLetter(value[0]) && value[0] != '_')
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                if (!char.IsLetterOrDigit(value[i]) && value[i] != '_')
                {
                    return false;
                }
            }

            return true;
        }
    }

    internal sealed class WorkflowScript
    {
        public WorkflowScript(IReadOnlyList<WorkflowStep> steps)
        {
            Steps = steps;
        }

        public IReadOnlyList<WorkflowStep> Steps { get; }
    }

    internal abstract class WorkflowStep
    {
        protected WorkflowStep(int lineNumber)
        {
            LineNumber = lineNumber;
        }

        public int LineNumber { get; }
    }

    internal sealed class WorkflowCommandStep : WorkflowStep
    {
        public WorkflowCommandStep(int lineNumber, WorkflowCommand command)
            : base(lineNumber)
        {
            Command = command;
        }

        public WorkflowCommand Command { get; }
    }

    internal sealed class WorkflowLoopStep : WorkflowStep
    {
        public WorkflowLoopStep(int lineNumber, IReadOnlyList<WorkflowStep> children, int maxIterations = 0)
            : base(lineNumber)
        {
            Children = children;
            MaxIterations = maxIterations;
        }

        public IReadOnlyList<WorkflowStep> Children { get; }
        public int MaxIterations { get; }
    }

    internal sealed class WorkflowScanStep : WorkflowStep
    {
        public WorkflowScanStep(int lineNumber, IReadOnlyList<WorkflowStep> children)
            : base(lineNumber)
        {
            Children = children;
        }

        public IReadOnlyList<WorkflowStep> Children { get; }
    }

    internal sealed class WorkflowIfStep : WorkflowStep
    {
        public WorkflowIfStep(int lineNumber, WorkflowCommand condition, IReadOnlyList<WorkflowStep> children)
            : base(lineNumber)
        {
            Condition = condition;
            Children = children;
        }

        public WorkflowCommand Condition { get; }
        public IReadOnlyList<WorkflowStep> Children { get; }
    }

    internal sealed class WorkflowBreakStep : WorkflowStep
    {
        public WorkflowBreakStep(int lineNumber)
            : base(lineNumber)
        {
        }
    }

    internal sealed class WorkflowContinueStep : WorkflowStep
    {
        public WorkflowContinueStep(int lineNumber)
            : base(lineNumber)
        {
        }
    }

    internal sealed class WorkflowCommand
    {
        public WorkflowCommand(
            int lineNumber,
            string name,
            IReadOnlyList<WorkflowValue> arguments,
            IReadOnlyDictionary<string, WorkflowValue> keywords)
        {
            LineNumber = lineNumber;
            Name = name;
            Arguments = arguments;
            Keywords = keywords;
        }

        public int LineNumber { get; }
        public string Name { get; }
        public IReadOnlyList<WorkflowValue> Arguments { get; }
        public IReadOnlyDictionary<string, WorkflowValue> Keywords { get; }
    }

    internal sealed class WorkflowValue
    {
        private WorkflowValue(WorkflowValueKind kind, string? text, double number, IReadOnlyList<WorkflowValue>? items)
        {
            Kind = kind;
            Text = text;
            Number = number;
            Items = items;
        }

        public WorkflowValueKind Kind { get; }
        public string? Text { get; }
        public double Number { get; }
        public IReadOnlyList<WorkflowValue>? Items { get; }

        public static WorkflowValue String(string value) => new(WorkflowValueKind.String, value, 0, null);
        public static WorkflowValue Identifier(string value) => new(WorkflowValueKind.Identifier, value, 0, null);
        public static WorkflowValue Numeric(double value) => new(WorkflowValueKind.Number, null, value, null);
        public static WorkflowValue Tuple(IReadOnlyList<WorkflowValue> values) => new(WorkflowValueKind.Tuple, null, 0, values);

        public string AsString() => Text ?? string.Empty;
        public double AsNumber() => Number;
        public bool AsBoolean() => string.Equals(Text, "true", StringComparison.OrdinalIgnoreCase);

        public bool TryAsPoint(out Point point)
        {
            point = Point.Empty;
            if (Kind == WorkflowValueKind.Tuple && Items != null && Items.Count == 2 &&
                Items[0].Kind == WorkflowValueKind.Number && Items[1].Kind == WorkflowValueKind.Number)
            {
                point = new Point((int)Math.Round(Items[0].Number), (int)Math.Round(Items[1].Number));
                return true;
            }
            return false;
        }

        public Point AsPoint()
        {
            if (TryAsPoint(out var p)) return p;
            throw new InvalidOperationException("Value is not a 2-element numeric tuple (Point).");
        }

        public bool TryAsRectangle(out Rectangle rectangle)
        {
            rectangle = Rectangle.Empty;
            if (Kind == WorkflowValueKind.Tuple && Items != null && Items.Count == 4 &&
                Items.All(i => i.Kind == WorkflowValueKind.Number))
            {
                int x1 = (int)Math.Round(Items[0].Number);
                int y1 = (int)Math.Round(Items[1].Number);
                int x2 = (int)Math.Round(Items[2].Number);
                int y2 = (int)Math.Round(Items[3].Number);
                rectangle = Rectangle.FromLTRB(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
                return rectangle.Width > 0 && rectangle.Height > 0;
            }
            return false;
        }

        public Rectangle AsRectangle()
        {
            if (TryAsRectangle(out var r)) return r;
            throw new InvalidOperationException("Value is not a 4-element numeric tuple (Rectangle).");
        }
    }

    internal enum WorkflowValueKind
    {
        String,
        Identifier,
        Number,
        Tuple
    }

    internal sealed class WorkflowParseException : Exception
    {
        public WorkflowParseException(int lineNumber, string message)
            : base($"Line {lineNumber}: {message}")
        {
            LineNumber = lineNumber;
        }

        public int LineNumber { get; }
    }

    internal readonly struct WorkflowSourceLine
    {
        public WorkflowSourceLine(int lineNumber, int indent, string text)
        {
            LineNumber = lineNumber;
            Indent = indent;
            Text = text;
        }

        public int LineNumber { get; }
        public int Indent { get; }
        public string Text { get; }
    }
}
