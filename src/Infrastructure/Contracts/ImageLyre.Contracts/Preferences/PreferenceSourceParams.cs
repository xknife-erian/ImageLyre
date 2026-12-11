namespace ImageLyre.Contracts.Preferences;

/// <summary>首选项的来源信息，说明这条首选项由哪个模块声明。</summary>
/// <param name="ModuleId">模块 Id，取插件声明里的 Id。</param>
/// <param name="ModuleName">模块显示名称。</param>
/// <param name="Description">首选项描述，供界面提示与文档使用。</param>
public record PreferenceSourceParams(string ModuleId = "",
                                    string ModuleName = "",
                                    string Description = "");
