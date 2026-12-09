namespace ApplicationController.Settings;

internal class SettingValues
{
    public string ApplicationName { get; set; } = "";
    public List<string> ApplicationNamePrefixes { get; set; } = [];
    public string ServerInstructions { get; set; } = "";
}
