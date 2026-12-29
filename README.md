<p align="center">
  <a href="https://github.com/NickeManarin/ScreenToGif" target="_blank">
    <img align="center" alt="screen recorder" src="https://nickemanarin.github.io/ScreenToGif-Website/logos/ms-icon-144x144.png" />
  </a>
</p>

<p align="center">
  <a href="https://github.com/NickeManarin/ScreenToGif/stargazers" target="_blank">
    <img alt="GitHub stars" src="https://img.shields.io/github/stars/NickeManarin/ScreenToGif.svg" />
  </a>

  <a href="https://github.com/NickeManarin/ScreenToGif/releases" target="_blank">
    <img alt="All releases" src="https://img.shields.io/github/downloads/NickeManarin/ScreenToGif/total.svg" />
  </a>

  <a href="https://chocolatey.org/packages/screentogif" target="_blank">
    <img alt="All Chocolatey releases" src="https://img.shields.io/chocolatey/dt/screentogif.svg" />
  </a>
</p>

<h1 align="center">
  ScreenToGif 🎬
  <a href="http://www.screentogif.com/" target="_blank">screentogif.com</a>
</h1>

<p align="center">This tool allows you to record a selected area of your <strong>screen</strong>, live feed from your <strong>webcam</strong> or live drawings from a <strong>sketchboard</strong>. Afterward, you can edit and save the animation as a gif, apng, video, psd or png image.</p>

<p align="center">
  <a href="https://github.com/NickeManarin/ScreenToGif/releases" target="_blank">
    <img align="center" alt="download" src="https://nickemanarin.github.io/ScreenToGif-Website/wiki/download-now.png"/>
  </a>
</p>

<p align="center">
  <a href="https://www.microsoft.com/en-us/p/screentogif/9n3sqk8pds8g" target="_blank">
    <img align="center" alt="download Microsoft Store" src="https://nickemanarin.github.io/ScreenToGif-Website/wiki/download-store.png"/>
  </a>

  <a href="https://chocolatey.org/packages/screentogif" target="_blank">
    <img align="center" alt="Download from Chocolatey" src="https://nickemanarin.github.io/ScreenToGif-Website/wiki/download-chocolatey.png"/>
  </a>
</p>

<p align="center">
  <g-emoji ios-version="6.0" fallback-src="https://assets-cdn.github.com/images/icons/emoji/unicode/26a0.png" alias="warning">⚠️</g-emoji>
  Attention, it requires <a href="https://dotnet.microsoft.com/en-us/download/dotnet/11.0/runtime">.NET 11 Desktop Runtime</a> (or above).
  <g-emoji ios-version="6.0" fallback-src="https://assets-cdn.github.com/images/icons/emoji/unicode/26a0.png" alias="warning">⚠️</g-emoji>
</p>

<p align="center">
  <a href="https://github.com/NickeManarin/ScreenToGif/releases/latest" target="_blank">
    <img alt="Latest GitHub release" src="https://img.shields.io/github/release/nickemanarin/screentogif.svg" />
  </a>

  <a href="https://chocolatey.org/packages/screentogif" target="_blank">
    <img alt="Latest Chocolatey release" src="https://img.shields.io/chocolatey/v/screentogif.svg" />
  </a>

  <a href="https://github.com/NickeManarin/ScreenToGif/wiki/Help" target="_blank">
    <img alt="Documentation WIP" src="https://img.shields.io/badge/Docs-WIP-red.svg" />
  </a>

  <a href="https://github.com/NickeManarin/ScreenToGif/issues" target="_blank">
    <img alt="Issues" src="https://img.shields.io/github/issues/NickeManarin/ScreenToGif.svg" />
  </a>

  <a style="text-decoration:none" href="https://discord.gg/XgEqDHX">
    <img src="https://img.shields.io/discord/318260719680356352.svg" alt="Discord" />
  </a>
</p>

## Linux application

The Windows application uses `GifRecorder.sln`. The Linux application uses Avalonia and lives in `ScreenToGif.Linux/`. You can record your screen, webcam, or drawing, then edit the frames on a timeline and export the result.

See [the Linux build and run guide](ScreenToGif.Linux/README.md) for prerequisites, distribution notes, Makefile shortcuts, publishing, and desktop-launcher installation.

StartUp opens the recorders, Editor, and Options. Use `--editor`, `--webcam`, `--board`, or `--options` to open a window directly.

* [Recorder](ScreenToGif.Linux/docs/recorder.md) captures a screen region on X11 or a selected monitor or window on Wayland.
* [Webcam](ScreenToGif.Linux/docs/webcam.md) previews and records the selected camera.
* [Board](ScreenToGif.Linux/docs/board.md) records as you draw or erase. Stop opens the recording in the Editor. You can also insert a Board recording into an existing project.

On Ubuntu, install the .NET 11 SDK and FFmpeg (`ffmpeg` and `ffprobe` must be on `PATH`). No additional .NET workload is required.

```bash
dotnet build ScreenToGif.Linux.sln
dotnet test ScreenToGif.Linux.Tests/ScreenToGif.Linux.Tests.csproj
dotnet run --project ScreenToGif.Linux/ScreenToGif.Linux.csproj
dotnet run --project ScreenToGif.Linux/ScreenToGif.Linux.csproj -- --editor
```

The Linux Recorder supports:

* capturing a region per second, per minute, per hour, or one frame at a time with Snap;
* pausing and resuming;
* stamping each frame with the delay it was actually on screen when recording per second at a free frame rate, and with the fixed delay that mode calls for otherwise;
* recording the pointer and, optionally, counting down before starting;
* opening the result in the Editor.

The Linux editor supports:

* importing still images, animated GIF/APNG files, and common video formats through the picker or drag-and-drop;
* selecting one or more frames, reordering, deleting, and retiming them;
* annotating frames, inserting recordings and applying tasks to new recordings
* exchanging Windows `.stg` and Linux `.stg-linux` projects
* exporting GIF, APNG, WebP, MP4, WebM, AVI, MKV, MOV and ZIP archives of PNGs
* uploading an exported file to a signed HTTPS destination.

Screen recording uses X11 frame capture or, on Wayland, a monitor/window chosen through the desktop ScreenCast portal and PipeWire. Wayland capture additionally requires GStreamer with the PipeWire plugin and video library; see the [Linux requirements](ScreenToGif.Linux/README.md#requirements). Webcam capture goes through FFmpeg's V4L2 input and needs read access to a `/dev/video*` node, so a sandboxed package would need a PipeWire or desktop-portal path first. Editing imported media depends on none of X11, Wayland, or desktop portal capture.
	
<h2>Would you like to help the project?</h2>

 * PayPal donation: [![PayPal page](https://img.shields.io/badge/donate-Paypal-fd8200.svg)](https://www.paypal.com/cgi-bin/webscr?cmd=_donations&business=JCY2BGLULSWVJ&lc=US&item_name=ScreenToGif&item_number=screentogif&currency_code=USD&bn=PP%2dDonationsBF%3abtn_donateCC_LG%2egif%3aNonHosted)
 * Patreon subscription: [![Patreon subscription](https://img.shields.io/badge/subscribe-Patreon-orange.svg)](https://www.patreon.com/nicke)
 * Ko-fi donation: [![ko-fi](https://www.ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/B0B7Y5Z9)
 * Flattr subscription: https://flattr.com/@NickeManarin/domain/screentogif.com 
 * Steam wishlist: [![Steam wishlist](https://img.shields.io/badge/donate-Steam-171a21.svg)](http://steamcommunity.com/id/nickesm/wishlist)
 * GOG Galaxy wishlist: https://www.gog.com/u/Nickesm/wishlist
 * Amazon wishlist: https://www.amazon.com/hz/wishlist/ls/2S54SRWY2K8KF?ref_=wl_share
 * Feedback (reporting bugs, ideas, etc) [![Author's Twitter](https://img.shields.io/badge/Twitter-%40NickeManarin-blue.svg)](https://twitter.com/NickeManarin)
 * [Anyone can still contribute to the localization of the app/website/installer](https://github.com/NickeManarin/ScreenToGif/blob/master/LOCALIZATION.md)
 * Create a review. :)


<h2>Please, avoid selling this app as yours</h2>
I don't care if you copy the source code to use in your project, but please avoid simply changing the name and selling as your work. 
That's not why I'm sharing the source code, at all.

<h2>Screenshots</h2>

<p align="center">
 <img align="center" alt="start up" src="https://nickemanarin.github.io/ScreenToGif-Website/media/Recorder.png" />
</p>

<p align="center">
 <img align="center" alt="start up" src="https://nickemanarin.github.io/ScreenToGif-Website/media/Startup.png" />
</p>

<p align="center">
  <img align="center" alt="editor" src="https://nickemanarin.github.io/ScreenToGif-Website/media/Editor.gif" />
</p>

<p align="center">
  <img align="center" alt="option" src="https://nickemanarin.github.io/ScreenToGif-Website/media/Options.gif" />
</p>

<p align="center">
  <img align="center" alt="keystrokes" src="https://nickemanarin.github.io/ScreenToGif-Website/media/Keys.gif" />
</p>

<h2>Mentions</h2>

<table>
	<tr>
		<th>Website</th>
	</tr>
	<tr>
		<td><a href="https://www.chip.de/downloads/Screen-To-Gif_65993193.html">Chip</a></td>
	</tr>
	<tr>
		<td><a href="https://www.softpedia.com/get/Multimedia/Graphic/Graphic-Others/Screen-to-Gif.shtml">Softpedia</a></td>
	</tr>
	<tr>
		<td><a href="https://www.portablefreeware.com/index.php?id=2895">PortableFreeware</a></td>
	</tr>
</table>

<h2>The creator also distributes this app via these websites</h2>

* [Chocolatey](https://chocolatey.org/packages/screentogif)
* [FOSSHUB](https://www.fosshub.com/ScreenToGif.html)
* [Microsoft Store](https://www.microsoft.com/en-us/p/screentogif/9n3sqk8pds8g)
