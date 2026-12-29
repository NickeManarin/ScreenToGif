using ScreenToGif.Linux.Services;
using Xunit;

namespace ScreenToGif.Linux.Tests;

public sealed class FfmpegToolTests
{
    [Fact]
    public void Package_manager_folders_are_searched_after_the_ones_already_on_the_path()
    {
        Assert.Equal("/usr/bin:/bin:/opt/homebrew/bin:/usr/local/bin:/opt/local/bin",
            FfmpegTool.WithMacToolFolders("/usr/bin:/bin"));
        Assert.Equal("/usr/local/bin:/usr/bin:/opt/homebrew/bin:/opt/local/bin",
            FfmpegTool.WithMacToolFolders("/usr/local/bin:/usr/bin"));
    }
}
