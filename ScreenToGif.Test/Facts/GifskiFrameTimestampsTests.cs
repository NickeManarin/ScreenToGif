using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ScreenToGif.Domain.Enums;
using ScreenToGif.Util;
using Xunit;

namespace ScreenToGif.Test.Facts;

public class GifskiFrameTimestampsTests
{
    private readonly List<(uint Index, double Timestamp)> _sent = new();

    [Theory]
    [InlineData(new[] { 1000 }, new[] { 1d })]
    [InlineData(new[] { 1000, 1000 }, new[] { 1d, 2d })]
    [InlineData(new[] { 500, 1000, 2000 }, new[] { 2d, 2.5, 3.5 })]
    [InlineData(new[] { 1000, 10 }, new[] { 0.02, 1.02 })]
    public void EachFrameIsSentOnceShiftedByTheLastDelay(int[] delays, double[] expected)
    {
        //Replaces the native function, so that the Gifski library is not needed.
        var gifski = (GifskiInterop)RuntimeHelpers.GetUninitializedObject(typeof(GifskiInterop));
        GC.SuppressFinalize(gifski);

        var field = typeof(GifskiInterop).GetField("_addPngFrame", BindingFlags.NonPublic | BindingFlags.Instance);
        field.SetValue(gifski, Delegate.CreateDelegate(field.FieldType, this, nameof(AddPngFrame)));

        for (var i = 0; i < delays.Length; i++)
            gifski.AddFrame(IntPtr.Zero, (uint)i, "", delays[i], delays[^1] / 1000d);

        Assert.Equal(Enumerable.Range(0, delays.Length).Select(i => (uint)i), _sent.Select(s => s.Index));
        Assert.Equal(expected, _sent.Select(s => Math.Round(s.Timestamp, 6)));
    }

    private GifskiErrorCodes AddPngFrame(IntPtr handle, uint index, string path, double timestamp)
    {
        _sent.Add((index, timestamp));
        return GifskiErrorCodes.Ok;
    }
}
