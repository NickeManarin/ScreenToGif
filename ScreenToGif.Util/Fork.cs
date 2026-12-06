using System.Windows;

namespace ScreenToGif.Util;

/// <summary>
/// Settings that make this build MyScreenToGif, a fork of ScreenToGif by Nicke Manarin.
/// They're kept in one place so merging changes from the original project stays simple.
/// </summary>
public static class Fork
{
    /// <summary>
    /// The name shown in window titles, the system tray and the About page.
    /// The executable, settings and temporary folders keep the original "ScreenToGif" name, so existing settings keep working.
    /// </summary>
    public const string AppName = "MyScreenToGif";

    public const string Maintainer = "Martin Harris";

    /// <summary>
    /// The GitHub repository of this fork, as owner/name.
    /// </summary>
    public const string Repository = "BlackMael/ScreenToGif";

    public const string RepositoryUrl = "https://github.com/" + Repository;

    public const string OriginalRepositoryUrl = "https://github.com/NickeManarin/ScreenToGif";

    /// <summary>
    /// The original feedback form emails the original author, so it's hidden in this fork.
    /// </summary>
    public const bool IsFeedbackEnabled = false;

    /// <summary>
    /// The original update check downloads and installs the original project's releases, which would replace this fork.
    /// It stays off until this fork publishes its own releases.
    /// </summary>
    public const bool IsUpdateCheckEnabled = false;

    public static Visibility FeedbackVisibility => IsFeedbackEnabled ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility UpdateVisibility => IsUpdateCheckEnabled ? Visibility.Visible : Visibility.Collapsed;
}
