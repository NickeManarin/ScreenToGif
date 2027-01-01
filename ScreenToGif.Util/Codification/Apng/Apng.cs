using ScreenToGif.Util.Codification.Apng.Chunks;
using System.IO;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PixelFormats = System.Windows.Media.PixelFormats;

namespace ScreenToGif.Util.Codification.Apng;

/// <summary>
/// Apng encoder and decoder.
/// https://en.wikipedia.org/wiki/APNG
/// https://wiki.mozilla.org/APNG_Specification
/// https://www.w3.org/TR/PNG/
/// </summary>
public class Apng : IDisposable
{
    public enum DisposeOps
    {
        None = 0,
        Background = 1,
        Previous = 2
    }

    public enum BlendOps
    {
        Source = 0,
        Over = 1
    }


    #region Properties

    /// <summary>
    /// The stream which the apng is written on.
    /// </summary>
    private Stream InternalStream { get; set; }

    /// <summary>
    /// The total number of frames.
    /// </summary>
    internal int FrameCount { get; set; } = 0;

    /// <summary>
    /// Repeat Count for the apng.
    /// </summary>
    internal int RepeatCount { get; set; } = 0;

    /// <summary>
    /// True if it's the first frame of the apng.
    /// </summary>
    private bool IsFirstFrame { get; set; } = true;

    /// <summary>
    /// The sequence number of frame.
    /// </summary>
    private int SequenceNumber { get; set; } = 0;

    #endregion

    #region Internal chunks

    /// <summary>
    /// The image header chunk.
    /// </summary>
    public IhdrChunk Ihdr { get; private set; }

    /// <summary>
    /// The animation control chunk.
    /// </summary>
    public ActlChunk Actl { get; private set; }

    /// <summary>
    /// All the chunks of the Png, except IHDR, acTL and IEND.
    /// </summary>
    internal List<Chunk> Chunks { get; } = new();

    #endregion


    public Apng(Stream stream, int frameCount, int repeatCount)
    {
        InternalStream = stream;
        FrameCount = frameCount;
        RepeatCount = repeatCount;
    }

    public Apng(Stream stream)
    {
        InternalStream = stream;
    }

    public void AddFrame(string path, Int32Rect rect, int delay = 66)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (IsFirstFrame)
            {
                //Png Header: 8 bytes.
                InternalStream.WriteBytes(stream.ReadBytes(8));

                //IHDR chunk. 13 bytes (Length + Type + CRC, 4 bytes each) = 25 bytes.
                InternalStream.WriteBytes(stream.ReadBytes(25));

                //acTL: Animation control chunk. 8 bytes (Length + Type + CRC, 4 bytes each) = 20 bytes.
                InternalStream.WriteUInt32(BitHelper.ConvertEndian(8u)); //Length, 4 bytes.
                InternalStream.WriteBytes(Encoding.ASCII.GetBytes("acTL")); //Chunk type, 4 bytes.
                InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)FrameCount)); //NumFrames, 4 bytes.
                InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)RepeatCount)); //NumPlays, 4 bytes.
                InternalStream.WriteUInt32(BitHelper.ConvertEndian(CrcHelper.Calculate(InternalStream.PeekBytes(InternalStream.Position - 12, 12)))); //CRC, 4 bytes.
            }

            //fcTL: Frame control chunk. 26 bytes (Length + Type + CRC, 4 bytes each) = 38 bytes.
            InternalStream.WriteUInt32(BitHelper.ConvertEndian(26u)); //Length, 4 bytes.
            InternalStream.WriteBytes(Encoding.ASCII.GetBytes("fcTL")); //Chunk type, 4 bytes.
            InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)SequenceNumber++)); //SequenceNumber, 4 bytes.
            InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)rect.Width)); //Width, 4 bytes.
            InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)rect.Height)); //Height, 4 bytes.
            InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)rect.X)); //OffsetX, 4 bytes.
            InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)rect.Y)); //OffsetY, 4 bytes.
            var (numerator, denominator) = GetFrameDelay(delay);
            InternalStream.WriteUInt16(BitHelper.ConvertEndian(numerator)); //Delay numerator, 2 bytes.
            InternalStream.WriteUInt16(BitHelper.ConvertEndian(denominator)); //Delay denominator, 2 bytes.

            if (IsFirstFrame)
            {
                InternalStream.WriteByte((byte)DisposeOps.None); //DisposeOp, 1 byte.
                InternalStream.WriteByte((byte)BlendOps.Source); //BlendOp, 1 byte.
            }
            else
            {
                InternalStream.WriteByte((byte)DisposeOps.None); //DisposeOp, 1 byte.
                InternalStream.WriteByte((byte)BlendOps.Over); //BlendOp, 1 byte.
            }

            InternalStream.WriteUInt32(BitHelper.ConvertEndian(CrcHelper.Calculate(InternalStream.PeekBytes(InternalStream.Position - 30, 30)))); //CRC, 4 bytes.

            //fdAT: Frame data chunk. 4 + n bytes (Length + Type + CRC, 4 bytes each) = 16 + n bytes, where n is the frame data.
            var dataList = GetData(stream);

            foreach (var data in dataList)
            {
                if (IsFirstFrame)
                {
                    InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)data.Length)); //Length, 4 bytes.
                    InternalStream.WriteBytes(Encoding.ASCII.GetBytes("IDAT")); //Chunk type, 4 bytes.
                    InternalStream.WriteBytes(data); //Frame data, n bytes.
                    InternalStream.WriteUInt32(BitHelper.ConvertEndian(CrcHelper.Calculate(InternalStream.PeekBytes(InternalStream.Position - (data.Length + 4), data.Length + 4)))); //CRC, 4 bytes.
                }
                else
                {
                    InternalStream.WriteUInt32(BitHelper.ConvertEndian(4 + (uint)data.Length)); //Length, 4 bytes.
                    InternalStream.WriteBytes(Encoding.ASCII.GetBytes("fdAT")); //Chunk type, 4 bytes.
                    InternalStream.WriteUInt32(BitHelper.ConvertEndian((uint)SequenceNumber++)); //SequenceNumber, 4 bytes.
                    InternalStream.WriteBytes(data); //Frame data, n bytes.
                    InternalStream.WriteUInt32(BitHelper.ConvertEndian(CrcHelper.Calculate(InternalStream.PeekBytes(InternalStream.Position - (data.Length + 8), data.Length + 8)))); //CRC, 4 bytes.
                }
            }

            IsFirstFrame = false;
        }
    }

    private static (ushort Numerator, ushort Denominator) GetFrameDelay(int milliseconds)
    {
        if (milliseconds <= ushort.MaxValue)
            return ((ushort)milliseconds, 1000);

        //Both fields in fcTL are unsigned 16-bit values. Reduce the fraction before losing precision.
        var divisor = (int)BigInteger.GreatestCommonDivisor(milliseconds, 1000);
        if (milliseconds / divisor <= ushort.MaxValue)
            return ((ushort)(milliseconds / divisor), (ushort)(1000 / divisor));

        //Use the largest denominator that fits, up to the format limit of 65535 seconds.
        var denominator = Math.Max(1, ushort.MaxValue * 1000 / milliseconds);
        var numerator = Math.Min(ushort.MaxValue, Math.Round(milliseconds * denominator / 1000d));
        return ((ushort)numerator, (ushort)denominator);
    }

    private static IEnumerable<byte[]> GetData(Stream ms)
    {
        ms.Position = 8 + 25;

        var list = new List<byte[]>();

        while (ms.CanRead)
        {
            var length = BitHelper.ConvertEndian(ms.ReadUInt32());
            var chunkType = Encoding.ASCII.GetString(ms.ReadBytes(4));
            var data = ms.ReadBytes(length);

            if (chunkType == "IDAT")
                list.Add(data);

            if (chunkType == "IEND")
                break;

            ms.ReadUInt32();
        }

        return list;
    }

    public bool ReadFrames()
    {
        //Png header, 8 bytes.
        if (!InternalStream.ReadBytes(8).SequenceEqual(new byte[] {137, 80, 78, 71, 13, 10, 26, 10}))
            throw new Exception("Invalid file format, expected PNG signature not found.");

        //IHDR chunk, 25 bytes.
        Ihdr = IhdrChunk.Read(InternalStream);

        var masterSequence = 0;
        var frameGroupId = -1;

        //Read frames.
        while (InternalStream.CanRead)
        {
            //The acTL chunk can come after other chunks (pHYs, iCCP, sRGB, etc), but always before the image data.
            if (Actl == null)
            {
                var chunkType = Encoding.ASCII.GetString(InternalStream.PeekBytes(InternalStream.Position + 4, 4));

                //If there's no animation control chunk, it's a normal Png.
                if (chunkType is "IDAT" or "IEND")
                    return false;

                if (chunkType == "acTL")
                {
                    //aCTl chunk, 16 bytes.
                    Actl = ActlChunk.Read(InternalStream);
                    continue;
                }
            }

            //Tries to read any chunk, except IEND.
            var chunk = Chunk.Read(InternalStream, masterSequence++);

            //End reached, prematurely or not.
            if (chunk == null || chunk.ChunkType == "IEND")
                break;

            //Chunks can be grouped into frames.
            if (new[] {"fcTL", "fdAT", "IDAT"}.Contains(chunk.ChunkType))
            {
                if (chunk.ChunkType == "fcTL")
                    frameGroupId++;

                chunk.FrameGroupId = frameGroupId;
            }

            Chunks.Add(chunk);
        }

        return true;
    }

    public ApngFrame GetFrame(int index)
    {
        //Build each frame using:
        //Starting blocks: IHDR, tIME, zTXt, tEXt, iTXt, pHYs, sPLT, (iCCP | sRGB), sBIT, gAMA, cHRM, PLTE, tRNS, hIST, bKGD.
        //Image data: IDAT.
        //End block: IEND.

        var chunks = Chunks.Where(w => w.FrameGroupId == index).ToList();
        var otherChunks = Chunks.Where(w => w.FrameGroupId == -1 && w.ChunkType != "IDAT").ToList();

        if (!chunks.Any())
            return null;

        var frame = new ApngFrame();

        //First frame • Second frame
        //Default image is part of the animation:       fcTL + IDAT • fcTL + fdAT
        //Default image isn't part of the animation:    IDAT • fcTL + fdAT

        if (chunks[0].ChunkType == "fcTL")
        {
            var fctl = FctlChunk.Read(chunks[0].Length, chunks[0].ChunkData);
            frame.Delay = fctl.DelayNum == 0 ? 10 : (int)(fctl.DelayNum / (fctl.DelayDen == 0 ? 100d : fctl.DelayDen) * 1000d);
            frame.Width = fctl.Width;
            frame.Height = fctl.Height;
            frame.Left = fctl.XOffset;
            frame.Top = fctl.YOffset;
            frame.ColorType = Ihdr.ColorType;
            frame.BitDepth = Ihdr.BitDepth;
            frame.DisposeOp = fctl.DisposeOp;
            frame.BlendOp = fctl.BlendOp;

            using (var stream = new MemoryStream())
            {
                //Png signature, 8 bytes.
                stream.WriteBytes(new byte[] {137, 80, 78, 71, 13, 10, 26, 10});

                //Image header chunk. 25 bytes.
                Ihdr.Write(stream, fctl.Width, fctl.Height);

                //Any other auxiliary chunks.
                foreach (var other in otherChunks)
                    other.Write(stream);

                //Frame has multiple chunks.
                if (chunks.Count > 2)
                {
                    var datas = new List<byte[]>();

                    //Data chunks.
                    for (var i = 1; i < chunks.Count; i++)
                    {
                        switch (chunks[i].ChunkType)
                        {
                            case "fdAT":
                            {
                                var fdat = FdatChunk.Read(chunks[i].Length, chunks[i].ChunkData);
                                datas.Add(fdat.FrameData);
                                break;
                            }
                            case "IDAT":
                            {
                                var idat = IdatChunk.Read(chunks[i].Length, chunks[i].ChunkData);
                                datas.Add(idat.FrameData);
                                break;
                            }
                        }
                    }

                    //Write combined frame data.
                    var length = datas.Sum(s => s.Length);

                    stream.WriteUInt32(BitHelper.ConvertEndian((uint)length)); //4 bytes.
                    stream.WriteBytes(Encoding.ASCII.GetBytes("IDAT")); //4 bytes.
                    stream.WriteBytes(datas.SelectMany(s => s).ToArray()); //XX bytes.
                    stream.WriteUInt32(BitHelper.ConvertEndian(CrcHelper.Calculate(stream.PeekBytes(stream.Position - (length + 4), length + 4)))); //CRC, 4 bytes.
                }
                else
                {
                    switch (chunks[1].ChunkType)
                    {
                        case "fdAT":
                        {
                            var fdat = FdatChunk.Read(chunks[1].Length, chunks[1].ChunkData);
                            fdat.Write(stream);
                            break;
                        }
                        case "IDAT":
                        {
                            var idat = IdatChunk.Read(chunks[1].Length, chunks[1].ChunkData);
                            idat.Write(stream);
                            break;
                        }
                    }
                }

                //End chunk.
                stream.WriteUInt32(BitHelper.ConvertEndian(0u)); //Chunk length, 4 bytes.
                stream.WriteBytes(Encoding.ASCII.GetBytes("IEND")); //Chunk type, 4 bytes.
                stream.WriteUInt32(BitHelper.ConvertEndian(CrcHelper.Calculate(stream.PeekBytes(stream.Position - 4, 4)))); //CRC, 4 bytes.

                //Gets the whole Png.
                frame.ImageData = stream.ToArray();
            }
        }
        else
        {
            //This is not supposed to happen.
            //All chunks with an FrameGroupId are grouped with a starting fcTL, ending with a IDAT or fdAT chunk.
            LogWriter.Log(new Exception("Missing fcTL on frame number " + index), $"It was not possible to read frame number {index}");
            return null;
        }

        return frame;
    }

    public static BitmapSource MakeFrame(System.Drawing.Size fullSize, BitmapSource rawFrame, ApngFrame frame, BitmapSource baseFrame)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            if (baseFrame != null)
            {
                var fullRect = new Rect(0, 0, fullSize.Width, fullSize.Height);
                context.DrawImage(frame.BlendOp == BlendOps.Source ? ClearArea(baseFrame, frame) : baseFrame,  fullRect);
            }

            var rect = new Rect(frame.Left, frame.Top, frame.Width, frame.Height);
            context.DrawImage(rawFrame, rect);
        }

        //The sizes above are in pixels, so the DPI of the image (pHYs chunk) can't be used, or else the frame would be scaled.
        var bitmap = new RenderTargetBitmap(fullSize.Width, fullSize.Height, 96D, 96D, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        if (bitmap.CanFreeze && !bitmap.IsFrozen)
            bitmap.Freeze();

        return bitmap;
    }

    public static bool IsFullFrame(ApngFrame metadata, System.Drawing.Size fullSize)
    {
        return metadata.Left == 0 && metadata.Top == 0 && metadata.Width == fullSize.Width && metadata.Height == fullSize.Height;
    }

    public static BitmapSource ClearArea(BitmapSource frame, ApngFrame metadata)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var fullRect = new Rect(0, 0, frame.PixelWidth, frame.PixelHeight);
            var clearRect = new Rect(metadata.Left, metadata.Top, metadata.Width, metadata.Height);
            var clip = Geometry.Combine(new RectangleGeometry(fullRect), new RectangleGeometry(clearRect), GeometryCombineMode.Exclude, null);

            context.PushClip(clip);
            context.DrawImage(frame, fullRect);
        }

        var bitmap = new RenderTargetBitmap(frame.PixelWidth, frame.PixelHeight, frame.DpiX, frame.DpiY, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        if (bitmap.CanFreeze && !bitmap.IsFrozen)
            bitmap.Freeze();

        return bitmap;
    }

    public void Dispose()
    {
        //IEND: The end of the Png datastream. 0 bytes (Length + Type + CRC, 4 bytes each) = 12 bytes.
        InternalStream.WriteUInt32(BitHelper.ConvertEndian(0u)); //Length, 4 bytes.
        InternalStream.WriteBytes(Encoding.ASCII.GetBytes("IEND")); //Chunk type, 4 bytes.
        InternalStream.WriteUInt32(BitHelper.ConvertEndian(CrcHelper.Calculate(InternalStream.PeekBytes(InternalStream.Position - 4, 4)))); //CRC, 4 bytes.

        InternalStream.Flush();
        //Resets the stream position to save afterwards.
        InternalStream.Position = 0;
    }
}