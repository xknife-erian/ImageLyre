using System.Collections.Frozen;
using ImageLyre.Contracts.ActionConditions;

namespace ImageLyre.Module.ActionConditions.Internal;

/// <summary>注册表使用的第一版布尔条件语法：条件键、true/false、!、&amp;&amp;、|| 与括号。</summary>
/// <remarks>
/// 词法与递归下降语法都只在本文件内可见；语法错误由 <see cref="TryParse"/> 以错误文本返回，
/// 不向调用方抛出。条件键按点分层标识符解析，缺失键在求值时按 false 读取。
/// </remarks>
internal static class ConditionExpressionParser
{
    /// <summary>尝试解析一个布尔条件表达式。</summary>
    /// <param name="expression">待解析的表达式；空白或空串按语法失败处理。</param>
    /// <param name="parsed">成功时的引用键与语法树。</param>
    /// <param name="error">失败时的人类可读错误说明；成功时为 <see langword="null"/>。</param>
    /// <returns>解析成功为 <see langword="true"/>。</returns>
    public static bool TryParse(string? expression, out ParsedCondition? parsed, out string? error)
    {
        parsed = null;
        error = null;

        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "条件表达式为空。";
            return false;
        }

        try
        {
            List<Token> tokens = new Lexer(expression).Tokenize();
            parsed = new Parser(tokens).Parse();
            return true;
        }
        catch (ConditionSyntaxException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private enum TokenKind
    {
        End,
        True,
        False,
        Not,
        And,
        Or,
        LeftParen,
        RightParen,
        Key,
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Position);

    private sealed class ConditionSyntaxException(string message) : Exception(message);

    private sealed class Lexer
    {
        private readonly string _expression;
        private int _position;

        public Lexer(string expression)
        {
            _expression = expression;
        }

        public List<Token> Tokenize()
        {
            var tokens = new List<Token>();

            while (true)
            {
                SkipWhitespace();

                if (_position >= _expression.Length)
                {
                    tokens.Add(new Token(TokenKind.End, string.Empty, _position + 1));
                    return tokens;
                }

                char current = _expression[_position];

                switch (current)
                {
                    case '!':
                        tokens.Add(new Token(TokenKind.Not, "!", _position + 1));
                        _position++;
                        break;
                    case '&':
                        tokens.Add(ReadDoubleOperator('&', TokenKind.And, "&&"));
                        break;
                    case '|':
                        tokens.Add(ReadDoubleOperator('|', TokenKind.Or, "||"));
                        break;
                    case '(':
                        tokens.Add(new Token(TokenKind.LeftParen, "(", _position + 1));
                        _position++;
                        break;
                    case ')':
                        tokens.Add(new Token(TokenKind.RightParen, ")", _position + 1));
                        _position++;
                        break;
                    default:
                        tokens.Add(ReadKeyOrFail());
                        break;
                }
            }
        }

        private Token ReadDoubleOperator(char symbol, TokenKind kind, string text)
        {
            int start = _position;

            if (start + 1 < _expression.Length && _expression[start + 1] == symbol)
            {
                _position += 2;
                return new Token(kind, text, start + 1);
            }

            throw new ConditionSyntaxException(
                $"位置 {start + 1}：不支持单个 '{symbol}'，请使用 '{text}'。");
        }

        private Token ReadKeyOrFail()
        {
            char current = _expression[_position];

            if (char.IsAsciiDigit(current))
            {
                throw new ConditionSyntaxException(
                    $"位置 {_position + 1}：不支持数值字面量或以数字开头的条件键。");
            }

            if (!char.IsAsciiLetter(current) && current != '_')
            {
                throw new ConditionSyntaxException(
                    $"位置 {_position + 1}：不支持的字符 '{current}'。");
            }

            int start = _position;

            while (_position < _expression.Length && IsKeyCharacter(_expression[_position]))
            {
                _position++;
            }

            string text = _expression.Substring(start, _position - start);

            if (!IsValidKey(text))
            {
                throw new ConditionSyntaxException(
                    $"位置 {start + 1}：条件键 '{text}' 的格式非法。");
            }

            if (text == "true")
            {
                return new Token(TokenKind.True, text, start + 1);
            }

            if (text == "false")
            {
                return new Token(TokenKind.False, text, start + 1);
            }

            return new Token(TokenKind.Key, text, start + 1);
        }

        private static bool IsKeyCharacter(char character)
            => char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or '-';

        private static bool IsValidKey(string key)
        {
            string[] segments = key.Split('.');

            if (segments.Length == 0)
            {
                return false;
            }

            foreach (string segment in segments)
            {
                if (segment.Length == 0)
                {
                    return false;
                }

                if (!char.IsAsciiLetter(segment[0]) && segment[0] != '_')
                {
                    return false;
                }

                for (int i = 1; i < segment.Length; i++)
                {
                    char character = segment[i];
                    if (!char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-'))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private void SkipWhitespace()
        {
            while (_position < _expression.Length && char.IsWhiteSpace(_expression[_position]))
            {
                _position++;
            }
        }
    }

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private readonly List<string> _keys = [];
        private readonly Dictionary<string, int> _keyIndices = new(StringComparer.Ordinal);
        private int _index;

        public Parser(List<Token> tokens)
        {
            _tokens = tokens;
        }

        public ParsedCondition Parse()
        {
            ConditionNode root = ParseOr();

            if (Current.Kind != TokenKind.End)
            {
                throw Syntax(Current.Position, $"条件表达式末尾有多余内容 '{Current.Text}'。");
            }

            return new ParsedCondition(_keys.ToArray(), root);
        }

        private Token Current => _tokens[_index];

        private Token Advance()
        {
            Token token = _tokens[_index];
            _index++;
            return token;
        }

        private ConditionNode ParseOr()
        {
            ConditionNode left = ParseAnd();

            while (Current.Kind == TokenKind.Or)
            {
                Advance();
                ConditionNode right = ParseAnd();
                left = new OrNode(left, right);
            }

            return left;
        }

        private ConditionNode ParseAnd()
        {
            ConditionNode left = ParseUnary();

            while (Current.Kind == TokenKind.And)
            {
                Advance();
                ConditionNode right = ParseUnary();
                left = new AndNode(left, right);
            }

            return left;
        }

        private ConditionNode ParseUnary()
        {
            if (Current.Kind == TokenKind.Not)
            {
                Advance();
                return new NotNode(ParseUnary());
            }

            return ParsePrimary();
        }

        private ConditionNode ParsePrimary()
        {
            Token token = Current;

            switch (token.Kind)
            {
                case TokenKind.LeftParen:
                    Advance();
                    ConditionNode inner = ParseOr();

                    if (Current.Kind != TokenKind.RightParen)
                    {
                        throw Syntax(Current.Position, "缺少 ')'。");
                    }

                    Advance();
                    return inner;
                case TokenKind.True:
                    Advance();
                    return new ConstantNode(true);
                case TokenKind.False:
                    Advance();
                    return new ConstantNode(false);
                case TokenKind.Key:
                    Advance();
                    return new KeyNode(GetKeyIndex(token.Text));
                case TokenKind.End:
                    throw Syntax(token.Position, "缺少操作数。");
                default:
                    throw Syntax(token.Position, $"意外的符号 '{token.Text}'。");
            }
        }

        private int GetKeyIndex(string key)
        {
            if (_keyIndices.TryGetValue(key, out int index))
            {
                return index;
            }

            index = _keys.Count;
            _keys.Add(key);
            _keyIndices.Add(key, index);
            return index;
        }

        private static ConditionSyntaxException Syntax(int position, string message)
            => new($"位置 {position}：{message}");
    }
}

/// <summary>一次成功解析的布尔表达式：去重后的引用键与语法树。</summary>
internal sealed class ParsedCondition
{
    /// <summary>创建解析结果。</summary>
    /// <param name="keys">用于求值下标的条件键数组。</param>
    /// <param name="root">语法树根节点。</param>
    public ParsedCondition(string[] keys, ConditionNode root)
    {
        Keys = keys;
        Root = root;
    }

    /// <summary>用于求值下标的条件键数组。</summary>
    public string[] Keys { get; }

    /// <summary>语法树根节点。</summary>
    public ConditionNode Root { get; }
}

/// <summary>布尔条件语法树节点；求值只读取传入的布尔快照。</summary>
internal abstract class ConditionNode
{
    /// <summary>在给定布尔快照上求值。</summary>
    /// <param name="values">按引用键下标排列的快照值。</param>
    /// <returns>布尔结果。</returns>
    public abstract bool Evaluate(bool[] values);
}

/// <summary>常量节点。</summary>
internal sealed class ConstantNode(bool value) : ConditionNode
{
    /// <inheritdoc />
    public override bool Evaluate(bool[] values) => value;
}

/// <summary>条件键节点。</summary>
internal sealed class KeyNode(int index) : ConditionNode
{
    /// <inheritdoc />
    public override bool Evaluate(bool[] values) => values[index];
}

/// <summary>逻辑非节点。</summary>
internal sealed class NotNode(ConditionNode operand) : ConditionNode
{
    /// <inheritdoc />
    public override bool Evaluate(bool[] values) => !operand.Evaluate(values);
}

/// <summary>逻辑与节点；按左到右短路，求值无副作用。</summary>
internal sealed class AndNode(ConditionNode left, ConditionNode right) : ConditionNode
{
    /// <inheritdoc />
    public override bool Evaluate(bool[] values) => left.Evaluate(values) && right.Evaluate(values);
}

/// <summary>逻辑或节点；按左到右短路，求值无副作用。</summary>
internal sealed class OrNode(ConditionNode left, ConditionNode right) : ConditionNode
{
    /// <inheritdoc />
    public override bool Evaluate(bool[] values) => left.Evaluate(values) || right.Evaluate(values);
}

/// <summary>编译后的布尔表达式句柄：持有引用键集，每次求值读取服务当前快照。</summary>
internal sealed class CompiledConditionExpression : IActionConditionExpression
{
    private readonly DefaultActionConditionStateService _service;
    private readonly string[] _keys;
    private readonly ConditionNode _root;
    private readonly FrozenSet<string> _referencedKeys;

    /// <summary>基于服务与解析结果创建句柄。</summary>
    /// <param name="service">提供状态快照的服务。</param>
    /// <param name="parsed">解析成功的表达式。</param>
    public CompiledConditionExpression(DefaultActionConditionStateService service, ParsedCondition parsed)
    {
        _service = service;
        _keys = parsed.Keys;
        _root = parsed.Root;
        _referencedKeys = parsed.Keys.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public IReadOnlySet<string> ReferencedKeys => _referencedKeys;

    /// <inheritdoc />
    public bool Evaluate() => _root.Evaluate(_service.SnapshotValues(_keys));
}
