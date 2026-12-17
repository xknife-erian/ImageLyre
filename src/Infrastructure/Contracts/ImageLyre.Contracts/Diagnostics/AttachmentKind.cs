namespace ImageLyre.Contracts.Diagnostics;

/// <summary>槽位附着物的稳定类别，用于槽位诊断投影而不暴露底层 CLR 附件类型。</summary>
public enum AttachmentKind
{
    /// <summary>工具栏按钮。</summary>
    ToolbarButton,

    /// <summary>辅助面板中的停靠页。</summary>
    DockPane,

    /// <summary>状态栏片段。</summary>
    StatusBar,

    /// <summary>通用内容附件。</summary>
    Content,

    /// <summary>当前适配器无法归类的附件；实际 CLR 类型由实现保留供详情使用。</summary>
    Other,
}
