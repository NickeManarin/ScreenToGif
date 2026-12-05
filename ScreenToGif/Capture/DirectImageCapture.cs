using ScreenToGif.Domain.Enums.Native;
using ScreenToGif.Domain.Exceptions;
using ScreenToGif.Model;
using ScreenToGif.Native.External;
using ScreenToGif.Native.Structs;
using ScreenToGif.Util;
using SharpGen.Runtime;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.DXGI.Debug;
using Box = Vortice.Mathematics.Box;
using MapFlags = Vortice.Direct3D11.MapFlags;
using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

namespace ScreenToGif.Capture;

/// <summary>
/// Frame capture using the DesktopDuplication API.
/// Adapted from:
/// https://github.com/ajorkowski/VirtualSpace
/// https://github.com/Microsoft/Windows-classic-samples/blob/master/Samples/DXGIDesktopDuplication
///
/// How to debug:
/// https://walbourn.github.io/dxgi-debug-device/
/// https://walbourn.github.io/direct3d-sdk-debug-layer-tricks/
/// https://devblogs.microsoft.com/cppblog/visual-studio-2015-and-graphics-tools-for-windows-10/
/// </summary>
internal class DirectImageCapture : BaseCapture
{
    #region Variables

    /// <summary>
    /// The current device being duplicated.
    /// </summary>
    protected internal ID3D11Device Device;

    /// <summary>
    /// The desktop duplication interface.
    /// </summary>
    protected internal IDXGIOutputDuplication DuplicatedOutput;

    /// <summary>
    /// The rotation of the screen.
    /// </summary>
    protected internal ModeRotation DisplayRotation;

    /// <summary>
    /// The texture used to copy the pixel data from the desktop to the destination image.
    /// </summary>
    protected internal ID3D11Texture2D StagingTexture;

    /// <summary>
    /// The texture used exclusively to be a backing texture when capturing the cursor shape.
    /// This texture will always hold only the desktop texture, without the cursor.
    /// </summary>
    protected internal ID3D11Texture2D BackingTexture;

    /// <summary>
    /// The texture used exclusively to be a backing texture when capturing screens which are rotated.
    /// </summary>
    protected internal ID3D11Texture2D TransformTexture;

    /// <summary>
    /// Texture used to merge the cursor with the background image (desktop).
    /// </summary>
    protected internal ID3D11Texture2D CursorStagingTexture;

    /// <summary>
    /// The buffer that holds all pixel data of the cursor.
    /// </summary>
    protected internal byte[] CursorShapeBuffer;

    /// <summary>
    /// The details of the cursor.
    /// </summary>
    protected internal OutduplPointerShapeInfo CursorShapeInfo;

    /// <summary>
    /// The previous position of the mouse cursor.
    /// </summary>
    protected internal OutduplPointerPosition PreviousPosition;

    /// <summary>
    /// The latest time in which a frame or metadata was captured.
    /// </summary>
    protected internal long LastProcessTime = 0;

    protected internal int OffsetLeft { get; set; }
    protected internal int OffsetTop { get; set; }
    protected internal int TrueLeft => Left + OffsetLeft;
    protected internal int TrueRight => Left + OffsetLeft + Width;
    protected internal int TrueTop => Top + OffsetTop;
    protected internal int TrueBottom => Top + OffsetTop + Height;

    /// <summary>
    /// Flag that holds the information whether the previous capture had a major crash.
    /// </summary>
    protected internal bool MajorCrashHappened = false;

    /// <summary>
    /// The feature levels that Direct3D 11 uses when none are specified (the levels SharpDX used to request).
    /// </summary>
    private static readonly FeatureLevel[] DefaultFeatureLevels =
    [
        FeatureLevel.Level_11_0,
        FeatureLevel.Level_10_1,
        FeatureLevel.Level_10_0,
        FeatureLevel.Level_9_3,
        FeatureLevel.Level_9_2,
        FeatureLevel.Level_9_1
    ];

    #endregion

    public override void Start(int delay, int left, int top, int width, int height, double dpi, ProjectInfo project)
    {
        base.Start(delay, left, top, width, height, dpi, project);

        //Only set as Started after actually finishing starting.
        WasStarted = false;

        Initialize();

        WasStarted = true;
    }

    public override void ResetConfiguration()
    {
        DisposeInternal();
        Initialize();
    }

    internal void Initialize()
    {
        MajorCrashHappened = false;

#if DEBUG
        Device = D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.Debug, DefaultFeatureLevels);

        if (DXGI.DXGIGetDebugInterface1(out IDXGIInfoQueue debug).Success)
        {
            using (debug)
            {
                debug.SetBreakOnSeverity(DXGI.DebugAll, InfoQueueMessageSeverity.Corruption, true);
                debug.SetBreakOnSeverity(DXGI.DebugAll, InfoQueueMessageSeverity.Error, true);
                debug.SetBreakOnSeverity(DXGI.DebugAll, InfoQueueMessageSeverity.Warning, true);
            }
        }

        if (DXGI.DXGIGetDebugInterface1(out IDXGIDebug debug2).Success)
        {
            using (debug2)
                debug2.ReportLiveObjects(DXGI.DebugDx, ReportLiveObjectFlags.Summary | ReportLiveObjectFlags.Detail);
        }
#else
        Device = D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.VideoSupport, DefaultFeatureLevels);
#endif

        using (var multiThread = Device.QueryInterface<ID3D11Multithread>())
            multiThread.SetMultithreadProtected(true);

        //Texture used to copy contents from the GPU to be accessible by the CPU.
        StagingTexture = CreateTexture(Width, Height, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read);

        //Texture that is used to receive the pixel data from the GPU.
        BackingTexture = CreateTexture(Width, Height, BindFlags.RenderTarget | BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None);

        using (var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>())
        {
            //Get the Output1 based on the current capture region position.
            using (var output1 = GetOutput(factory))
            {
                try
                {
                    //Make sure to run with the integrated graphics adapter if using a Microsoft hybrid system. https://stackoverflow.com/a/54196789/1735672
                    DuplicatedOutput = output1.DuplicateOutput(Device);
                }
                catch (SharpGenException e) when (e.ResultCode.Code == Vortice.DXGI.ResultCode.NotCurrentlyAvailable.Code)
                {
                    throw new Exception("Too many applications using the Desktop Duplication API. Please close one of the applications and try again.", e);
                }
                catch (SharpGenException e) when (e.ResultCode.Code == Vortice.DXGI.ResultCode.Unsupported.Code)
                {
                    throw new GraphicsConfigurationException("The Desktop Duplication API is not supported on this computer.", e);
                }
                catch (SharpGenException e) when (e.ResultCode.Code == Vortice.DXGI.ResultCode.InvalidCall.Code)
                {
                    throw new GraphicsConfigurationException("The Desktop Duplication API is not supported on this screen.", e);
                }
                catch (SharpGenException e) when (e.ResultCode.Code == Result.InvalidArg.Code)
                {
                    throw new GraphicsConfigurationException("Looks like that the Desktop Duplication API is not supported on this screen.", e);
                }
            }
        }
    }

    /// <summary>
    /// Get the correct Output1 based on region to be captured.
    /// </summary>
    private IDXGIOutput1 GetOutput(IDXGIFactory1 factory)
    {
        var outputs = new List<IDXGIOutput>();

        try
        {
            //Lists the outputs (screens) of all adapters (graphics cards).
            for (uint adapterIndex = 0; factory.EnumAdapters1(adapterIndex, out var adapter).Success; adapterIndex++)
            {
                using (adapter)
                {
                    for (uint outputIndex = 0; adapter.EnumOutputs(outputIndex, out var enumeratedOutput).Success; outputIndex++)
                        outputs.Add(enumeratedOutput);
                }
            }

            //Gets the output with the bigger area being intersected.
            var output = outputs.FirstOrDefault(f => f.Description.DeviceName == DeviceName) ??
                         outputs.OrderByDescending(f =>
                         {
                             var bounds = f.Description.DesktopCoordinates;
                             var x = Math.Max(Left, bounds.Left);
                             var num1 = Math.Min(Left + Width, bounds.Right);
                             var y = Math.Max(Top, bounds.Top);
                             var num2 = Math.Min(Top + Height, bounds.Bottom);

                             if (num1 >= x && num2 >= y)
                                 return num1 - x + num2 - y;

                             return 0;
                         }).FirstOrDefault();

            if (output == null)
                throw new Exception($"Could not find a proper output device for the area of L: {Left}, T: {Top}, Width: {Width}, Height: {Height}.");

            //Position adjustments, so the correct region is captured.
            var description = output.Description;
            OffsetLeft = description.DesktopCoordinates.Left;
            OffsetTop = description.DesktopCoordinates.Top;
            DisplayRotation = description.Rotation;

            //Texture that is used to receive the pixel data from the GPU.
            if (DisplayRotation != ModeRotation.Identity)
                TransformTexture = CreateTexture(Height, Width, BindFlags.RenderTarget | BindFlags.ShaderResource, ResourceUsage.Default, CpuAccessFlags.None);

            //Create textures in here, after detecting the orientation?

            //QueryInterface adds its own reference, so all enumerated outputs can be released below.
            return output.QueryInterface<IDXGIOutput1>();
        }
        catch (SharpGenException ex)
        {
            throw new Exception("Could not find the specified output device.", ex);
        }
        finally
        {
            foreach (var enumeratedOutput in outputs)
                enumeratedOutput.Dispose();
        }
    }

    /// <summary>
    /// Creates a single BGRA texture, the format used by the Desktop Duplication API.
    /// </summary>
    protected internal ID3D11Texture2D CreateTexture(int width, int height, BindFlags bindFlags, ResourceUsage usage, CpuAccessFlags cpuAccessFlags)
    {
        var description = new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, bindFlags, usage, cpuAccessFlags, 1, 0, ResourceOptionFlags.None);

        return Device.CreateTexture2D(description);
    }


    public override int Capture(FrameInfo frame)
    {
        var res = new Result(-1);

        try
        {
            //Try to get the duplicated output frame within given time.
            res = DuplicatedOutput.AcquireNextFrame(0, out var info, out var resource);

            if (FrameCount == 0 && (res.Failure || resource == null))
            {
                //Somehow, it was not possible to retrieve the resource, frame or metadata.
                resource?.Dispose();
                return FrameCount;
            }

            #region Process changes

            //Something on screen was moved or changed.
            if (info.TotalMetadataBufferSize > 0)
            {
                //Copy resource into memory that can be accessed by the CPU.
                using (var screenTexture = resource.QueryInterface<ID3D11Texture2D>())
                {
                    #region Moved rectangles

                    var movedRectangles = new OutduplMoveRect[info.TotalMetadataBufferSize];
                    DuplicatedOutput.GetFrameMoveRects((uint)movedRectangles.Length, movedRectangles, out var movedRegionsLength).CheckError();

                    for (var movedIndex = 0; movedIndex < movedRegionsLength / Marshal.SizeOf(typeof(OutduplMoveRect)); movedIndex++)
                    {
                        //Crop the destination rectangle to the screen area rectangle.
                        var left = Math.Max(movedRectangles[movedIndex].DestinationRect.Left, Left - OffsetLeft);
                        var right = Math.Min(movedRectangles[movedIndex].DestinationRect.Right, Left + Width - OffsetLeft);
                        var top = Math.Max(movedRectangles[movedIndex].DestinationRect.Top, Top - OffsetTop);
                        var bottom = Math.Min(movedRectangles[movedIndex].DestinationRect.Bottom, Top + Height - OffsetTop);

                        //Copies from the screen texture only the area which the user wants to capture.
                        if (right > left && bottom > top)
                        {
                            //Limit the source rectangle to the available size within the destination rectangle.
                            var sourceWidth = movedRectangles[movedIndex].SourcePoint.X + (right - left);
                            var sourceHeight = movedRectangles[movedIndex].SourcePoint.Y + (bottom - top);

                            Device.ImmediateContext.CopySubresourceRegion(StagingTexture, 0, (uint)(left - (Left - OffsetLeft)), (uint)(top - (Top - OffsetTop)), 0, screenTexture, 0, new Box(movedRectangles[movedIndex].SourcePoint.X, movedRectangles[movedIndex].SourcePoint.Y, 0, sourceWidth, sourceHeight, 1));
                        }
                    }

                    #endregion

                    #region Dirty rectangles

                    var dirtyRectangles = new RawRect[info.TotalMetadataBufferSize];
                    DuplicatedOutput.GetFrameDirtyRects((uint)dirtyRectangles.Length, dirtyRectangles, out var dirtyRegionsLength).CheckError();

                    for (var dirtyIndex = 0; dirtyIndex < dirtyRegionsLength / Marshal.SizeOf(typeof(RawRect)); dirtyIndex++)
                    {
                        //Crop screen positions and size to frame sizes.
                        var left = Math.Max(dirtyRectangles[dirtyIndex].Left, Left - OffsetLeft);
                        var right = Math.Min(dirtyRectangles[dirtyIndex].Right, Left + Width - OffsetLeft);
                        var top = Math.Max(dirtyRectangles[dirtyIndex].Top, Top - OffsetTop);
                        var bottom = Math.Min(dirtyRectangles[dirtyIndex].Bottom, Top + Height - OffsetTop);

                        //Copies from the screen texture only the area which the user wants to capture.
                        if (right > left && bottom > top)
                            Device.ImmediateContext.CopySubresourceRegion(StagingTexture, 0, (uint)(left - (Left - OffsetLeft)), (uint)(top - (Top - OffsetTop)), 0, screenTexture, 0, new Box(left, top, 0, right, bottom, 1));
                    }

                    #endregion
                }
            }

            #endregion

            #region Gets the image data

            //Maps the staging texture, so the CPU can read its pixels.
            var data = Device.ImmediateContext.Map(StagingTexture, 0, MapMode.Read, MapFlags.None);

            if (data.DataPointer == IntPtr.Zero)
            {
                Device.ImmediateContext.Unmap(StagingTexture, 0);
                resource?.Dispose();
                return FrameCount;
            }

            var bitmap = new System.Drawing.Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            var boundsRect = new System.Drawing.Rectangle(0, 0, Width, Height);

            //Copy pixels from screen capture Texture to the GDI bitmap.
            var mapDest = bitmap.LockBits(boundsRect, ImageLockMode.WriteOnly, bitmap.PixelFormat);
            var sourcePtr = data.DataPointer;
            var destPtr = mapDest.Scan0;

            for (var y = 0; y < Height; y++)
            {
                //Copy a single line.
                MemoryHelpers.CopyMemory(destPtr, sourcePtr, Width * 4);

                //Advance pointers.
                sourcePtr = IntPtr.Add(sourcePtr, (int)data.RowPitch);
                destPtr = IntPtr.Add(destPtr, mapDest.Stride);
            }

            //Release source and dest locks.
            bitmap.UnlockBits(mapDest);

            //Set frame details.
            FrameCount++;
            frame.Path = $"{Project.FullPath}{FrameCount}.png";
            frame.Delay = FrameRate.GetMilliseconds();
            frame.Image = bitmap;

            if (IsAcceptingFrames)
                BlockingCollection.Add(frame);

            #endregion

            Device.ImmediateContext.Unmap(StagingTexture, 0);

            resource?.Dispose();
            return FrameCount;
        }
        catch (SharpGenException se) when (se.ResultCode.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code)
        {
            return FrameCount;
        }
        catch (SharpGenException se) when (se.ResultCode.Code == Vortice.DXGI.ResultCode.DeviceRemoved.Code || se.ResultCode.Code == Vortice.DXGI.ResultCode.DeviceReset.Code)
        {
            //When the device gets lost or reset, the resources should be instantiated again.
            DisposeInternal();
            Initialize();

            return FrameCount;
        }
        catch (Exception ex)
        {
            LogWriter.Log(ex, "It was not possible to finish capturing the frame with DirectX.");

            MajorCrashHappened = true;

            if (IsAcceptingFrames)
                Application.Current.Dispatcher.Invoke(() => OnError.Invoke(ex));

            return FrameCount;
        }
        finally
        {
            try
            {
                //Only release the frame if there was a success in capturing it.
                if (res.Success)
                    DuplicatedOutput.ReleaseFrame().CheckError();
            }
            catch (Exception e)
            {
                LogWriter.Log(e, "It was not possible to release the frame.");
            }
        }
    }

    public override async Task<int> CaptureAsync(FrameInfo frame)
    {
        return await Task.Factory.StartNew(() => Capture(frame));
    }

    public override int CaptureWithCursor(FrameInfo frame)
    {
        var res = new Result(-1);

        try
        {
            //Try to get the duplicated output frame within given time.
            res = DuplicatedOutput.AcquireNextFrame(0, out var info, out var resource);

            //Checks how to proceed with the capture. It could have failed, or the screen, cursor or both could have been captured.
            if (FrameCount == 0 && info.LastMouseUpdateTime == 0 && (res.Failure || resource == null))
            {
                //Somehow, it was not possible to retrieve the resource, frame or metadata.
                resource?.Dispose();
                return FrameCount;
            }
            else if (FrameCount == 0 && info.TotalMetadataBufferSize == 0 && info.LastMouseUpdateTime > 0)
            {
                //Sometimes, the first frame has cursor info, but no screen changes.
                GetCursor(null, info, frame);
                resource?.Dispose();
                return FrameCount;
            }

            #region Process changes

            //Something on screen was moved or changed.
            if (info.TotalMetadataBufferSize > 0)
            {
                //Copies the screen data into memory that can be accessed by the CPU.
                using (var screenTexture = resource.QueryInterface<ID3D11Texture2D>())
                {
                    #region Moved rectangles

                    var movedRectangles = new OutduplMoveRect[info.TotalMetadataBufferSize];
                    DuplicatedOutput.GetFrameMoveRects((uint)movedRectangles.Length, movedRectangles, out var movedRegionsLength).CheckError();

                    for (var movedIndex = 0; movedIndex < movedRegionsLength / Marshal.SizeOf(typeof(OutduplMoveRect)); movedIndex++)
                    {
                        //Crop the destination rectangle to the screen area rectangle.
                        var left = Math.Max(movedRectangles[movedIndex].DestinationRect.Left, Left - OffsetLeft);
                        var right = Math.Min(movedRectangles[movedIndex].DestinationRect.Right, Left + Width - OffsetLeft);
                        var top = Math.Max(movedRectangles[movedIndex].DestinationRect.Top, Top - OffsetTop);
                        var bottom = Math.Min(movedRectangles[movedIndex].DestinationRect.Bottom, Top + Height - OffsetTop);

                        //Copies from the screen texture only the area which the user wants to capture.
                        if (right > left && bottom > top)
                        {
                            //Limit the source rectangle to the available size within the destination rectangle.
                            var sourceWidth = movedRectangles[movedIndex].SourcePoint.X + (right - left);
                            var sourceHeight = movedRectangles[movedIndex].SourcePoint.Y + (bottom - top);

                            Device.ImmediateContext.CopySubresourceRegion(BackingTexture, 0, (uint)(left - (Left - OffsetLeft)), (uint)(top - (Top - OffsetTop)), 0, screenTexture, 0, new Box(movedRectangles[movedIndex].SourcePoint.X, movedRectangles[movedIndex].SourcePoint.Y, 0, sourceWidth, sourceHeight, 1));
                        }
                    }

                    #endregion

                    #region Dirty rectangles

                    var dirtyRectangles = new RawRect[info.TotalMetadataBufferSize];
                    DuplicatedOutput.GetFrameDirtyRects((uint)dirtyRectangles.Length, dirtyRectangles, out var dirtyRegionsLength).CheckError();

                    for (var dirtyIndex = 0; dirtyIndex < dirtyRegionsLength / Marshal.SizeOf(typeof(RawRect)); dirtyIndex++)
                    {
                        //Crop screen positions and size to frame sizes.
                        var left = Math.Max(dirtyRectangles[dirtyIndex].Left, Left - OffsetLeft);
                        var right = Math.Min(dirtyRectangles[dirtyIndex].Right, Left + Width - OffsetLeft);
                        var top = Math.Max(dirtyRectangles[dirtyIndex].Top, Top - OffsetTop);
                        var bottom = Math.Min(dirtyRectangles[dirtyIndex].Bottom, Top + Height - OffsetTop);

                        //Copies from the screen texture only the area which the user wants to capture.
                        if (right > left && bottom > top)
                            Device.ImmediateContext.CopySubresourceRegion(BackingTexture, 0, (uint)(left - (Left - OffsetLeft)), (uint)(top - (Top - OffsetTop)), 0, screenTexture, 0, new Box(left, top, 0, right, bottom, 1));
                    }

                    #endregion
                }
            }

            if (info.TotalMetadataBufferSize > 0 || info.LastMouseUpdateTime > 0)
            {
                //Copy the captured desktop texture into a staging texture, in order to show the mouse cursor and not make the captured texture dirty with it.
                Device.ImmediateContext.CopyResource(StagingTexture, BackingTexture);

                //Gets the cursor image and merges with the staging texture.
                GetCursor(StagingTexture, info, frame);
            }

            //Saves the most recent capture time.
            LastProcessTime = Math.Max(info.LastPresentTime, info.LastMouseUpdateTime);

            #endregion

            #region Gets the image data

            //Get the desktop capture texture.
            var data = Device.ImmediateContext.Map(StagingTexture, 0, MapMode.Read, MapFlags.None);

            if (data.DataPointer == IntPtr.Zero)
            {
                Device.ImmediateContext.Unmap(StagingTexture, 0);
                resource?.Dispose();
                return FrameCount;
            }

            var bitmap = new System.Drawing.Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            var boundsRect = new System.Drawing.Rectangle(0, 0, Width, Height);

            //Copy pixels from screen capture Texture to the GDI bitmap.
            var mapDest = bitmap.LockBits(boundsRect, ImageLockMode.WriteOnly, bitmap.PixelFormat);
            var sourcePtr = data.DataPointer;
            var destPtr = mapDest.Scan0;

            for (var y = 0; y < Height; y++)
            {
                //Copy a single line.
                MemoryHelpers.CopyMemory(destPtr, sourcePtr, Width * 4);

                //Advance pointers.
                sourcePtr = IntPtr.Add(sourcePtr, (int)data.RowPitch);
                destPtr = IntPtr.Add(destPtr, mapDest.Stride);
            }

            //Releases the source and dest locks.
            bitmap.UnlockBits(mapDest);

            //Set frame details.
            FrameCount++;
            frame.Path = $"{Project.FullPath}{FrameCount}.png";
            frame.Delay = FrameRate.GetMilliseconds();
            frame.Image = bitmap;

            if (IsAcceptingFrames)
                BlockingCollection.Add(frame);

            #endregion

            Device.ImmediateContext?.Unmap(StagingTexture, 0);

            resource?.Dispose();
            return FrameCount;
        }
        catch (SharpGenException se) when (se.ResultCode.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code)
        {
            return FrameCount;
        }
        catch (SharpGenException se) when (se.ResultCode.Code == Vortice.DXGI.ResultCode.DeviceRemoved.Code || se.ResultCode.Code == Vortice.DXGI.ResultCode.DeviceReset.Code)
        {
            //When the device gets lost or reset, the resources should be instantiated again.
            DisposeInternal();
            Initialize();

            return FrameCount;
        }
        catch (Exception ex)
        {
            LogWriter.Log(ex, "It was not possible to finish capturing the frame with DirectX.");

            MajorCrashHappened = true;

            if (IsAcceptingFrames)
                Application.Current.Dispatcher.Invoke(() => OnError.Invoke(ex));

            return FrameCount;
        }
        finally
        {
            try
            {
                //Only release the frame if there was a success in capturing it.
                if (res.Success)
                    DuplicatedOutput.ReleaseFrame().CheckError();
            }
            catch (Exception e)
            {
                LogWriter.Log(e, "It was not possible to release the frame.");
            }
        }
    }

    public override async Task<int> CaptureWithCursorAsync(FrameInfo frame)
    {
        return await Task.Factory.StartNew(() => CaptureWithCursor(frame));
    }

    public override int ManualCapture(FrameInfo frame, bool showCursor = false)
    {
        var res = new Result(-1);

        try
        {
            //Try to get the duplicated output frame within given time.
            res = DuplicatedOutput.AcquireNextFrame(1000, out var info, out var resource);

            //Checks how to proceed with the capture. It could have failed, or the screen, cursor or both could have been captured.
            if (res.Failure || resource == null || (!showCursor && info.AccumulatedFrames == 0) || (showCursor && info.AccumulatedFrames == 0 && info.LastMouseUpdateTime <= LastProcessTime))
            {
                //Somehow, it was not possible to retrieve the resource, frame or metadata.
                //frame.WasDropped = true;
                //BlockingCollection.Add(frame);

                resource?.Dispose();
                return FrameCount;
            }
            else if (showCursor && info.AccumulatedFrames == 0 && info.LastMouseUpdateTime > LastProcessTime)
            {
                //Gets the cursor shape if the screen hasn't changed in between, so the cursor will be available for the next frame.
                GetCursor(null, info, frame);

                resource.Dispose();
                return FrameCount;
            }

            //Saves the most recent capture time.
            LastProcessTime = Math.Max(info.LastPresentTime, info.LastMouseUpdateTime);

            //Copy resource into memory that can be accessed by the CPU.
            using (var screenTexture = resource.QueryInterface<ID3D11Texture2D>())
            {
                if (showCursor)
                {
                    //Copies from the screen texture only the area which the user wants to capture.
                    Device.ImmediateContext.CopySubresourceRegion(BackingTexture, 0, 0, 0, 0, screenTexture, 0, new Box(TrueLeft, TrueTop, 0, TrueRight, TrueBottom, 1));

                    //Copy the captured desktop texture into a staging texture, in order to show the mouse cursor and not make the captured texture dirty with it.
                    Device.ImmediateContext.CopyResource(StagingTexture, BackingTexture);

                    //Gets the cursor image and merges with the staging texture.
                    GetCursor(StagingTexture, info, frame);
                }
                else
                {
                    //Copies from the screen texture only the area which the user wants to capture.
                    Device.ImmediateContext.CopySubresourceRegion(StagingTexture, 0, 0, 0, 0, screenTexture, 0, new Box(TrueLeft, TrueTop, 0, TrueRight, TrueBottom, 1));
                }
            }

            //Get the desktop capture texture.
            var data = Device.ImmediateContext.Map(StagingTexture, 0, MapMode.Read, MapFlags.None);

            if (data.DataPointer == IntPtr.Zero)
            {
                //frame.WasDropped = true;
                //BlockingCollection.Add(frame);

                Device.ImmediateContext.Unmap(StagingTexture, 0);
                resource.Dispose();
                return FrameCount;
            }

            #region Get image data

            var bitmap = new System.Drawing.Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            var boundsRect = new System.Drawing.Rectangle(0, 0, Width, Height);

            //Copy pixels from screen capture Texture to the GDI bitmap.
            var mapDest = bitmap.LockBits(boundsRect, ImageLockMode.WriteOnly, bitmap.PixelFormat);
            var sourcePtr = data.DataPointer;
            var destPtr = mapDest.Scan0;

            for (var y = 0; y < Height; y++)
            {
                //Copy a single line.
                MemoryHelpers.CopyMemory(destPtr, sourcePtr, Width * 4);

                //Advance pointers.
                sourcePtr = IntPtr.Add(sourcePtr, (int)data.RowPitch);
                destPtr = IntPtr.Add(destPtr, mapDest.Stride);
            }

            //Release source and dest locks.
            bitmap.UnlockBits(mapDest);

            //Set frame details.
            FrameCount++;
            frame.Path = $"{Project.FullPath}{FrameCount}.png";
            frame.Delay = FrameRate.GetMilliseconds();
            frame.Image = bitmap;
            BlockingCollection.Add(frame);

            #endregion

            Device.ImmediateContext.Unmap(StagingTexture, 0);

            resource.Dispose();
            return FrameCount;
        }
        catch (SharpGenException se) when (se.ResultCode.Code == Vortice.DXGI.ResultCode.WaitTimeout.Code)
        {
            return FrameCount;
        }
        catch (SharpGenException se) when (se.ResultCode.Code == Vortice.DXGI.ResultCode.DeviceRemoved.Code || se.ResultCode.Code == Vortice.DXGI.ResultCode.DeviceReset.Code)
        {
            //When the device gets lost or reset, the resources should be instantiated again.
            DisposeInternal();
            Initialize();

            return FrameCount;
        }
        catch (Exception ex)
        {
            LogWriter.Log(ex, "It was not possible to finish capturing the frame with DirectX.");

            MajorCrashHappened = true;
            OnError.Invoke(ex);
            return FrameCount;
        }
        finally
        {
            try
            {
                //Only release the frame if there was a success in capturing it.
                if (res.Success)
                    DuplicatedOutput.ReleaseFrame().CheckError();
            }
            catch (Exception e)
            {
                LogWriter.Log(e, "It was not possible to release the frame.");
            }
        }
    }

    public override async Task<int> ManualCaptureAsync(FrameInfo frame, bool showCursor = false)
    {
        return await Task.Factory.StartNew(() => ManualCapture(frame, showCursor));
    }


    protected internal bool GetCursor(ID3D11Texture2D screenTexture, OutduplFrameInfo info, FrameInfo frame)
    {
        //Prepare buffer array to hold the cursor shape.
        if (CursorShapeBuffer == null || info.PointerShapeBufferSize > CursorShapeBuffer.Length)
            CursorShapeBuffer = new byte[info.PointerShapeBufferSize];

        //If there's a cursor shape available to be captured.
        if (info.PointerShapeBufferSize > 0)
        {
            //Pin the buffer in order to pass the address as parameter later.
            var pinnedBuffer = GCHandle.Alloc(CursorShapeBuffer, GCHandleType.Pinned);
            var cursorBufferAddress = pinnedBuffer.AddrOfPinnedObject();

            //Load the cursor shape into the buffer.
            DuplicatedOutput.GetFramePointerShape(info.PointerShapeBufferSize, cursorBufferAddress, out _, out CursorShapeInfo).CheckError();

            //If the cursor is monochrome, it will return the cursor shape twice, one is the mask.
            if (CursorShapeInfo.Type == 1)
                CursorShapeInfo.Height /= 2;

            //The buffer must be unpinned, to free resources.
            pinnedBuffer.Free();
        }

        //Store the current cursor position, if it was moved.
        if (info.LastMouseUpdateTime != 0)
            PreviousPosition = info.PointerPosition;

        //TODO: In a future version, don't merge the cursor image in here, let the editor do that.
        //Saves the position of the cursor, so the editor can add the mouse events overlay later.
        frame.CursorX = PreviousPosition.Position.X - (Left - OffsetLeft);
        frame.CursorY = PreviousPosition.Position.Y - (Top - OffsetTop);

        //If the method is supposed to simply the get the cursor shape no shape was loaded before, there's nothing else to do.
        //if (CursorShapeBuffer?.Length == 0 || (info.LastPresentTime == 0 && info.LastMouseUpdateTime == 0) || !info.PointerPosition.Visible)
        if (screenTexture == null || CursorShapeBuffer?.Length == 0)// || !info.PointerPosition.Visible)
        {
            //FallbackCursorCapture(frame);

            //if (CursorShapeBuffer != null)
            return false;
        }

        //The Desktop Duplication API reports sizes as unsigned values, but the cut calculations below need negative numbers.
        var shapeWidth = (int)CursorShapeInfo.Width;
        var shapeHeight = (int)CursorShapeInfo.Height;
        var screenDescription = screenTexture.Description;

        //Don't let it bleed beyond the top-left corner, calculate the dimensions of the portion of the cursor that will appear.
        var leftCut = frame.CursorX;
        var topCut = frame.CursorY;
        var rightCut = (int)screenDescription.Width - (frame.CursorX + shapeWidth);
        var bottomCut = (int)screenDescription.Height - (frame.CursorY + shapeHeight);

        //Adjust to the hotspot offset, so it's possible to add the highlight correctly later.
        frame.CursorX += CursorShapeInfo.HotSpot.X;
        frame.CursorY += CursorShapeInfo.HotSpot.Y;

        //Don't try merging the textures if the cursor is out of bounds.
        if (leftCut + shapeWidth < 1 || topCut + shapeHeight < 1 || rightCut + shapeWidth < 1 || bottomCut + shapeHeight < 1)
            return false;

        var cursorLeft = Math.Max(leftCut, 0);
        var cursorTop = Math.Max(topCut, 0);
        var cursorWidth = leftCut < 0 ? shapeWidth + leftCut : rightCut < 0 ? shapeWidth + rightCut : shapeWidth;
        var cursorHeight = topCut < 0 ? shapeHeight + topCut : bottomCut < 0 ? shapeHeight + bottomCut : shapeHeight;

        //The staging texture must be able to hold all pixels.
        if (CursorStagingTexture == null || CursorStagingTexture.Description.Width != (uint)cursorWidth || CursorStagingTexture.Description.Height != (uint)cursorHeight)
        {
            //In order to change the size of the texture, I need to instantiate it again with the new size.
            CursorStagingTexture?.Dispose();
            CursorStagingTexture = CreateTexture(cursorWidth, cursorHeight, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Write);
        }

        //The region where the cursor is located is copied to the staging texture to act as the background when dealing with masks and transparency.
        //The cutout must be the exact region needed and it can't overflow. It's not allowed to try to cut outside of the screenTexture region.
        var region = new Box(cursorLeft, cursorTop, 0, cursorLeft + cursorWidth, cursorTop + cursorHeight, 1);

        //Copy from the screen the region in which the cursor is located.
        Device.ImmediateContext.CopySubresourceRegion(CursorStagingTexture, 0, 0, 0, 0, screenTexture, 0, region);

        //Get cursor details and draw it to the staging texture.
        DrawCursorShape(CursorStagingTexture, CursorShapeInfo, CursorShapeBuffer, leftCut < 0 ? leftCut * -1 : 0, topCut < 0 ? topCut * -1 : 0, cursorWidth, cursorHeight);

        //Copy back the cursor texture to the screen texture.
        Device.ImmediateContext.CopySubresourceRegion(screenTexture, 0, (uint)cursorLeft, (uint)cursorTop, 0, CursorStagingTexture, 0, null);

        return true;
    }

    private void DrawCursorShape(ID3D11Texture2D texture, OutduplPointerShapeInfo info, byte[] buffer, int leftCut, int topCut, int cursorWidth, int cursorHeight)
    {
        using (var surface = texture.QueryInterface<IDXGISurface>())
        {
            //Maps the surface, indicating that the CPU needs access to the data.
            var rect = surface.Map(Vortice.DXGI.MapFlags.Write);

            //Cursors can be divided into 3 types:
            switch (info.Type)
            {
                //Masked monochrome, a cursor which reacts with the background.
                case (uint)PointerShapeType.Monochrome:
                    DrawMonochromeCursor(leftCut, topCut, cursorWidth, cursorHeight, rect, (int)info.Pitch, buffer, (int)info.Height);
                    break;

                //Color, a colored cursor which supports transparency.
                case (uint)PointerShapeType.Color:
                    DrawColorCursor(leftCut, topCut, cursorWidth, cursorHeight, rect, (int)info.Pitch, buffer);
                    break;

                //Masked color, a mix of both previous types.
                case (uint)PointerShapeType.MaskedColor:
                    DrawMaskedColorCursor(leftCut, topCut, cursorWidth, cursorHeight, rect, (int)info.Pitch, buffer);
                    break;
            }

            surface.Unmap();
        }
    }

    private void DrawMonochromeCursor(int offsetX, int offsetY, int width, int height, DataRectangle rect, int pitch, byte[] buffer, int actualHeight)
    {
        var surfacePitch = (int)rect.Pitch;

        for (var row = offsetY; row < height; row++)
        {
            //128 in binary.
            byte mask = 0x80;

            //Simulate the offset, adjusting the mask.
            for (var off = 0; off < offsetX; off++)
            {
                if (mask == 0x01)
                    mask = 0x80;
                else
                    mask = (byte)(mask >> 1);
            }

            for (var col = offsetX; col < width; col++)
            {
                var pos = (row - offsetY) * surfacePitch + (col - offsetX) * 4;
                var and = (buffer[row * pitch + col / 8] & mask) == mask; //Mask is take from the first half of the cursor image.
                var xor = (buffer[row * pitch + col / 8 + actualHeight * pitch] & mask) == mask; //Mask is taken from the second half of the cursor image, hence the "+ height * pitch".

                //Reads current pixel and applies AND and XOR. (AND/XOR ? White : Black)
                Marshal.WriteByte(rect.DataPointer, pos, (byte)((Marshal.ReadByte(rect.DataPointer, pos) & (and ? 255 : 0)) ^ (xor ? 255 : 0)));
                Marshal.WriteByte(rect.DataPointer, pos + 1, (byte)((Marshal.ReadByte(rect.DataPointer, pos + 1) & (and ? 255 : 0)) ^ (xor ? 255 : 0)));
                Marshal.WriteByte(rect.DataPointer, pos + 2, (byte)((Marshal.ReadByte(rect.DataPointer, pos + 2) & (and ? 255 : 0)) ^ (xor ? 255 : 0)));
                Marshal.WriteByte(rect.DataPointer, pos + 3, (byte)((Marshal.ReadByte(rect.DataPointer, pos + 3) & 255) ^ 0));

                //Shifts the mask around until it reaches 1, then resets it back to 128.
                if (mask == 0x01)
                    mask = 0x80;
                else
                    mask = (byte)(mask >> 1);
            }
        }
    }

    private void DrawColorCursor(int offsetX, int offsetY, int width, int height, DataRectangle rect, int pitch, byte[] buffer)
    {
        var surfacePitch = (int)rect.Pitch;

        for (var row = offsetY; row < height; row++)
        {
            for (var col = offsetX; col < width; col++)
            {
                var surfaceIndex = (row - offsetY) * surfacePitch + (col - offsetX) * 4;
                var bufferIndex = row * pitch + col * 4;
                var alpha = buffer[bufferIndex + 3] + 1;

                if (alpha == 1)
                    continue;

                //Premultiplied alpha values.
                var invAlpha = 256 - alpha;
                alpha += 1;

                Marshal.WriteByte(rect.DataPointer, surfaceIndex, (byte)((alpha * buffer[bufferIndex] + invAlpha * Marshal.ReadByte(rect.DataPointer, surfaceIndex)) >> 8));
                Marshal.WriteByte(rect.DataPointer, surfaceIndex + 1, (byte)((alpha * buffer[bufferIndex + 1] + invAlpha * Marshal.ReadByte(rect.DataPointer, surfaceIndex + 1)) >> 8));
                Marshal.WriteByte(rect.DataPointer, surfaceIndex + 2, (byte)((alpha * buffer[bufferIndex + 2] + invAlpha * Marshal.ReadByte(rect.DataPointer, surfaceIndex + 2)) >> 8));
            }
        }
    }

    private void DrawMaskedColorCursor(int offsetX, int offsetY, int width, int height, DataRectangle rect, int pitch, byte[] buffer)
    {
        var surfacePitch = (int)rect.Pitch;

        //ImageUtil.ImageMethods.SavePixelArrayToFile(buffer, width, height, 4, System.IO.Path.GetFullPath(".\\MaskedColor.png"));

        for (var row = offsetY; row < height; row++)
        {
            for (var col = offsetX; col < width; col++)
            {
                var surfaceIndex = (row - offsetY) * surfacePitch + (col - offsetX) * 4;
                var bufferIndex = row * pitch + col * 4;
                var maskFlag = buffer[bufferIndex + 3];

                //Just copies the pixel color.
                if (maskFlag == 0)
                {
                    Marshal.WriteByte(rect.DataPointer, surfaceIndex, buffer[bufferIndex]);
                    Marshal.WriteByte(rect.DataPointer, surfaceIndex + 1, buffer[bufferIndex + 1]);
                    Marshal.WriteByte(rect.DataPointer, surfaceIndex + 2, buffer[bufferIndex + 2]);
                    return;
                }

                //Applies the XOR operation with the current color.
                Marshal.WriteByte(rect.DataPointer, surfaceIndex, (byte)(buffer[bufferIndex] ^ Marshal.ReadByte(rect.DataPointer, surfaceIndex)));
                Marshal.WriteByte(rect.DataPointer, surfaceIndex + 1, (byte)(buffer[bufferIndex + 1] ^ Marshal.ReadByte(rect.DataPointer, surfaceIndex + 1)));
                Marshal.WriteByte(rect.DataPointer, surfaceIndex + 2, (byte)(buffer[bufferIndex + 2] ^ Marshal.ReadByte(rect.DataPointer, surfaceIndex + 2)));
            }
        }
    }

    public override void Save(FrameInfo frame)
    {
        frame.Image?.Save(frame.Path);
        frame.Image?.Dispose();
        frame.Image = null;

        Project.Frames.Add(frame);
    }

    public override async Task Stop()
    {
        if (!WasStarted)
            return;

        //Stop the consumer thread first so it can finish using any DirectX resources before disposing them.
        await base.Stop();

        DisposeInternal();
    }

    internal void DisposeInternal()
    {
        Device.Dispose();

        if (MajorCrashHappened)
            return;

        BackingTexture.Dispose();
        StagingTexture.Dispose();
        DuplicatedOutput.Dispose();

        CursorStagingTexture?.Dispose();
    }


    [Obsolete]
    private void FallbackCursorCapture(FrameInfo frame)
    {
        //if (_justStarted && (CursorShapeBuffer?.Length ?? 0) == 0)
        {
            //_justStarted = false;

            //https://stackoverflow.com/a/6374151/1735672
            //Bitmap struct, is used to get the cursor shape when SharpDX fails to do so.
            var infoHeader = new BitmapInfoHeader();
            infoHeader.biSize = (uint)Marshal.SizeOf(infoHeader);
            infoHeader.biBitCount = 32;
            infoHeader.biClrUsed = 0;
            infoHeader.biClrImportant = 0;
            infoHeader.biCompression = 0;
            infoHeader.biHeight = -Height; //Negative, so the Y-axis will be positioned correctly.
            infoHeader.biWidth = Width;
            infoHeader.biPlanes = 1;

            try
            {
                var cursorInfo = new CursorInfo();
                cursorInfo.cbSize = Marshal.SizeOf(cursorInfo);

                if (!User32.GetCursorInfo(out cursorInfo))
                    return;

                if (cursorInfo.flags == Native.Constants.CursorShowing)
                {
                    var hicon = User32.CopyIcon(cursorInfo.hCursor);

                    if (hicon != IntPtr.Zero)
                    {
                        if (User32.GetIconInfo(hicon, out var iconInfo))
                        {
                            frame.CursorX = cursorInfo.ptScreenPos.X - Left;
                            frame.CursorY = cursorInfo.ptScreenPos.Y - Top;

                            var bitmap = new Bitmap();
                            var hndl = GCHandle.Alloc(bitmap, GCHandleType.Pinned);
                            var ptrToBitmap = hndl.AddrOfPinnedObject();
                            Gdi32.GetObject(iconInfo.hbmColor, Marshal.SizeOf<Bitmap>(), ptrToBitmap);
                            bitmap = Marshal.PtrToStructure<Bitmap>(ptrToBitmap);
                            hndl.Free();

                            //https://microsoft.public.vc.mfc.narkive.com/H1CZeqUk/how-can-i-get-bitmapinfo-object-from-bitmap-or-hbitmap
                            infoHeader.biHeight = bitmap.bmHeight;
                            infoHeader.biWidth = bitmap.bmWidth;
                            infoHeader.biBitCount = (ushort)bitmap.bmBitsPixel;

                            var w = (bitmap.bmWidth * bitmap.bmBitsPixel + 31) / 8;
                            CursorShapeBuffer = new byte[w * bitmap.bmHeight];

                            var windowDeviceContext = User32.GetWindowDC(IntPtr.Zero);
                            var compatibleBitmap = Gdi32.CreateCompatibleBitmap(windowDeviceContext, Width, Height);

                            Gdi32.GetDIBits(windowDeviceContext, compatibleBitmap, 0, (uint)infoHeader.biHeight, CursorShapeBuffer, ref infoHeader, DibColorModes.RgbColors);

                            //CursorShapeInfo = new OutduplPointerShapeInfo();
                            //CursorShapeInfo.Type = (int)PointerShapeType.Color;
                            //CursorShapeInfo.Width = bitmap.bmWidth;
                            //CursorShapeInfo.Height = bitmap.bmHeight;
                            //CursorShapeInfo.Pitch = w;
                            //CursorShapeInfo.HotSpot = new RawPoint(0, 0);

                            //if (frame.CursorX > 0 && frame.CursorY > 0)
                            //    Native.DrawIconEx(_compatibleDeviceContext, frame.CursorX - iconInfo.xHotspot, frame.CursorY - iconInfo.yHotspot, cursorInfo.hCursor, 0, 0, 0, IntPtr.Zero, 0x0003);

                            //Native.SelectObject(CompatibleDeviceContext, OldBitmap);
                            //Native.DeleteObject(compatibleBitmap);
                            //Native.DeleteDC(CompatibleDeviceContext);
                            //Native.ReleaseDC(IntPtr.Zero, windowDeviceContext);
                        }

                        Gdi32.DeleteObject(iconInfo.hbmColor);
                        Gdi32.DeleteObject(iconInfo.hbmMask);
                    }

                    User32.DestroyIcon(hicon);
                }

                Gdi32.DeleteObject(cursorInfo.hCursor);
            }
            catch (Exception e)
            {
                LogWriter.Log(e, "Impossible to get the cursor");
            }
        }
    }
}