/// <summary>
/// Where the Wizard Quest keeps its files. Rule: a folder named Level, Gameplay or Fx belongs to that builder
/// (source files and generated assets alike); Contract and Settings are shared (QUEST-SPEC.md, "File ownership").
/// </summary>
public static class QuestPaths
{
    public const string Root = "Assets/Quest";
    public const string Scenes = Root + "/Scenes";
    public const string Settings = Root + "/Settings";
    public const string SpellTable = Settings + "/QuestSpells.asset";
    public const string Lighting = Settings + "/QuestLighting.lighting";

    /// <summary>Generated assets of one builder: Assets/Quest/&lt;kind&gt;/&lt;owner&gt;, e.g. Folder("Materials", "Level").</summary>
    public static string Folder(string kind, string owner)
    {
        return Root + "/" + kind + "/" + owner;
    }
}
