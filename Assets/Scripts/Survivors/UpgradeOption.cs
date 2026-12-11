using System;

// 升级选项：标题 + 说明 + 生效动作。只在运行时由 SurvivorPlayer 现场生成，
// 不进 Inspector；效果就写在生成它的那行 apply 里，改数值只动那一行
public class UpgradeOption
{
    public string title;
    public string description;
    public Action apply;
}
