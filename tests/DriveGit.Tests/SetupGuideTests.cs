using DriveGit.Drive;

namespace DriveGit.Tests;

public class SetupGuideTests
{
    [Fact]
    public void Steps_FourStepsInOrderWithExpectedUrls()
    {
        Assert.Equal(4, SetupGuide.Steps.Count);
        Assert.Equal([1, 2, 3, 4], SetupGuide.Steps.Select(s => s.Number).ToArray());
        Assert.Equal("https://console.cloud.google.com/projectcreate", SetupGuide.Steps[0].Url);
        Assert.Equal("https://console.cloud.google.com/apis/library/drive.googleapis.com", SetupGuide.Steps[1].Url);
        Assert.Equal("https://console.cloud.google.com/apis/credentials/consent", SetupGuide.Steps[2].Url);
        Assert.Equal("https://console.cloud.google.com/auth/clients/create", SetupGuide.Steps[3].Url);
    }

    [Fact]
    public void Step3_TitleMentionsContactInformationAndTestUsersFallback()
    {
        Assert.Contains("contact information", SetupGuide.Steps[2].Title);
        Assert.Contains("Test users", SetupGuide.Steps[2].Title);
    }

    [Fact]
    public void Step4_TitleMentionsCreateClientAndDesktopApp()
    {
        Assert.Contains("Create client", SetupGuide.Steps[3].Title);
        Assert.Contains("Desktop app", SetupGuide.Steps[3].Title);
    }
}
