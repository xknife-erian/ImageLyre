using FluentAssertions;
using ImageLyre.Contracts.ActionConditions;
using ImageLyre.Module.ActionConditions.Internal;
using Xunit;

namespace ImageLyre.Module.ActionConditions.Tests;

/// <summary>守住第一期 When 语法、优先级、缺失键按 false、引用键集、编译句柄与编译诊断。</summary>
public sealed class ConditionExpressionTests
{
    [Fact(DisplayName = "1.常量 true 编译成功、引用键集为空且求值为 true")]
    public void Test001()
    {
        using DefaultActionConditionStateService service = TestService.Create(out RecordingLogger logger);

        // Act
        bool compiled = service.TryCompileCondition(
            "true",
            out IActionConditionExpression? expression,
            out string? error);

        // Assert
        compiled.Should().BeTrue();
        error.Should().BeNull();
        expression.Should().NotBeNull();
        expression!.ReferencedKeys.Should().BeEmpty();
        expression.Evaluate().Should().BeTrue();
        logger.Messages.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.常量 false 编译成功、引用键集为空且求值为 false")]
    public void Test002()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);

        // Act
        bool compiled = service.TryCompileCondition(
            "false",
            out IActionConditionExpression? expression,
            out string? error);

        // Assert
        compiled.Should().BeTrue();
        error.Should().BeNull();
        expression!.ReferencedKeys.Should().BeEmpty();
        expression.Evaluate().Should().BeFalse();
    }

    [Fact(DisplayName = "3.&& 优先级高于 ||，表达式按当前状态动态求值")]
    public void Test003()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        bool compiled = service.TryCompileCondition(
            "editor.a || editor.b && editor.c",
            out IActionConditionExpression? expression,
            out string? error);

        // Act
        bool allMissing = expression!.Evaluate();
        service.SetActionCondition("editor.b", true);
        service.SetActionCondition("editor.c", true);
        bool bAndC = expression.Evaluate();
        service.SetActionCondition("editor.c", false);
        bool aTrue = expression.Evaluate();
        service.SetActionCondition("editor.a", true);
        bool aTrueWithCFalse = expression.Evaluate();

        // Assert
        compiled.Should().BeTrue();
        error.Should().BeNull();
        allMissing.Should().BeFalse();
        bAndC.Should().BeTrue();
        aTrue.Should().BeFalse();
        aTrueWithCFalse.Should().BeTrue();
    }

    [Fact(DisplayName = "4.括号改变运算顺序，((a || b) && c) 与无括号结果不同")]
    public void Test004()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        bool compiled = service.TryCompileCondition(
            "(editor.a || editor.b) && editor.c",
            out IActionConditionExpression? expression,
            out string? error);
        service.SetActionCondition("editor.a", true);

        // Act
        bool cMissing = expression!.Evaluate();
        service.SetActionCondition("editor.c", true);
        bool aAndC = expression.Evaluate();

        // Assert
        compiled.Should().BeTrue();
        error.Should().BeNull();
        cMissing.Should().BeFalse();
        aAndC.Should().BeTrue();
    }

    [Theory(DisplayName = "5.一元取反与缺失键按 false 参与运算")]
    [InlineData("!editor.missing", true)]
    [InlineData("!!editor.missing", false)]
    [InlineData("!true", false)]
    [InlineData("!false", true)]
    [InlineData("editor.missing || true", true)]
    [InlineData("editor.missing && true", false)]
    [InlineData("!editor.missing && !editor.missing", true)]
    public void Test005(string expressionText, bool expected)
    {
        using DefaultActionConditionStateService service = TestService.Create(out RecordingLogger logger);

        // Act
        bool compiled = service.TryCompileCondition(
            expressionText,
            out IActionConditionExpression? expression,
            out string? error);
        bool actual = expression!.Evaluate();

        // Assert
        compiled.Should().BeTrue();
        error.Should().BeNull();
        actual.Should().Be(expected);
        logger.Messages.Should().BeEmpty();
    }

    [Fact(DisplayName = "6.引用键集包含全部出现过的键并去重，常量不进入引用键集")]
    public void Test006()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);

        // Act
        bool compiled = service.TryCompileCondition(
            "!editor.a && (editor.b || editor.c) && editor.d && editor.b",
            out IActionConditionExpression? expression,
            out string? error);

        // Assert
        compiled.Should().BeTrue();
        error.Should().BeNull();
        expression!.ReferencedKeys.Should().BeEquivalentTo(
            new[] { "editor.a", "editor.b", "editor.c", "editor.d" });
        expression.Evaluate().Should().BeFalse();
        service.SetActionCondition("editor.b", true);
        service.SetActionCondition("editor.d", true);
        expression.Evaluate().Should().BeTrue();
        service.SetActionCondition("editor.a", true);
        expression.Evaluate().Should().BeFalse();
    }

    [Fact(DisplayName = "7.编译句柄每次求值读取当前快照，状态变化影响下一次求值")]
    public void Test007()
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        bool compiled = service.TryCompileCondition(
            "editor.a && !editor.b",
            out IActionConditionExpression? expression,
            out string? error);

        // Act
        service.SetActionCondition("editor.a", true);
        bool aTrue = expression!.Evaluate();
        service.SetActionCondition("editor.b", true);
        bool bTrue = expression.Evaluate();
        service.RemoveActionCondition("editor.b");
        bool bRemoved = expression.Evaluate();

        // Assert
        compiled.Should().BeTrue();
        error.Should().BeNull();
        aTrue.Should().BeTrue();
        bTrue.Should().BeFalse();
        bRemoved.Should().BeTrue();
    }

    [Theory(DisplayName = "8.空表达式与各类语法错误返回 false、空句柄与错误说明并记录 LYRE-COND-001")]
    [InlineData("", "条件表达式为空")]
    [InlineData("   ", "条件表达式为空")]
    [InlineData(null, "条件表达式为空")]
    [InlineData("editor.a &&", "缺少操作数")]
    [InlineData("&& editor.a", "意外的符号")]
    [InlineData("editor.a ||", "缺少操作数")]
    [InlineData("editor.a & editor.b", "不支持单个 '&'")]
    [InlineData("editor.a | editor.b", "不支持单个 '|'")]
    [InlineData("editor.a == editor.b", "不支持的字符")]
    [InlineData("editor.a = true", "不支持的字符")]
    [InlineData("(editor.a", "缺少 ')'")]
    [InlineData("editor.a)", "多余内容")]
    [InlineData("()", "意外的符号")]
    [InlineData("editor.a editor.b", "多余内容")]
    [InlineData("!", "缺少操作数")]
    [InlineData("1", "数值字面量")]
    [InlineData("\"x\"", "不支持的字符")]
    [InlineData("editor..a", "格式非法")]
    [InlineData(".editor", "不支持的字符")]
    [InlineData("editor.", "格式非法")]
    [InlineData("editor.a && && editor.b", "意外的符号")]
    [InlineData("editor.a || || editor.b", "意外的符号")]
    [InlineData("editor.a + editor.b", "不支持的字符")]
    [InlineData("editor.a && (editor.b || editor.c", "缺少 ')'")]
    [InlineData("true false", "多余内容")]
    [InlineData("!()", "意外的符号")]
    public void Test008(string? expressionText, string expectedErrorFragment)
    {
        using DefaultActionConditionStateService service = TestService.Create(out RecordingLogger logger);

        // Act
        bool compiled = service.TryCompileCondition(
            expressionText!,
            out IActionConditionExpression? expression,
            out string? error);

        // Assert
        compiled.Should().BeFalse();
        expression.Should().BeNull();
        error.Should().Contain(expectedErrorFragment);
        logger.Messages.Should().Contain(message => message.Contains("LYRE-COND-001"));
    }

    [Theory(DisplayName = "9.EvaluateCondition 对合法表达式按当前状态求值")]
    [InlineData("editor.a", true)]
    [InlineData("!editor.a", false)]
    [InlineData("editor.missing", false)]
    [InlineData("editor.missing || true", true)]
    [InlineData("editor.a && true", true)]
    [InlineData("false", false)]
    public void Test009(string expressionText, bool expected)
    {
        using DefaultActionConditionStateService service = TestService.Create(out _);
        service.SetActionCondition("editor.a", true);

        // Act
        bool actual = service.EvaluateCondition(expressionText);

        // Assert
        actual.Should().Be(expected);
    }

    [Theory(DisplayName = "10.EvaluateCondition 对非法表达式返回 false 并记录 LYRE-COND-001")]
    [InlineData("editor.a &&")]
    [InlineData(null)]
    [InlineData("")]
    public void Test010(string? expressionText)
    {
        using DefaultActionConditionStateService service = TestService.Create(out RecordingLogger logger);

        // Act
        bool actual = service.EvaluateCondition(expressionText!);

        // Assert
        actual.Should().BeFalse();
        logger.Messages.Should().Contain(message => message.Contains("LYRE-COND-001"));
    }
}
