namespace ApplicationController.Settings;

internal class SettingValues
{
    public string ApplicationName { get; set; } = "";
    public List<string> ApplicationNamePrefixes { get; set; } = [];
    public string ServerInstructions { get; set; } = "";
    public string VideoCapturePath { get; set; } = "";

    public List<Application> Applications { get; set; } = [];
}

internal class Application
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}
