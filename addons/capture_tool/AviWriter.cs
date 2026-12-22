using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CaptureTool;

// Minimal Motion-JPEG AVI writer (video only). Every frame is one JPEG.
public sealed class AviWriter : IDisposable
{
    private const uint HasIndex = 0x10, KeyFrame = 0x10;

    private readonly BinaryWriter _w;
    private readonly List<(uint Offset, uint Size)> _index = new();
    private readonly int _width, _height, _fps;
    private long _riffSize, _totalFrames, _streamLength, _moviSize, _moviStart;
    private uint _largest;

    public int Frames => _index.Count;
    public long Bytes => _w.BaseStream.Position;

    public AviWriter(string path, int width, int height, int fps)
    {
        (_width, _height, _fps) = (width, height, fps);
        _w = new BinaryWriter(File.Create(path));
        WriteHeader();
    }

    public void AddFrame(byte[] jpeg)
    {
        _index.Add(((uint)(_w.BaseStream.Position - _moviStart), (uint)jpeg.Length));
        _largest = Math.Max(_largest, (uint)jpeg.Length);
        Tag("00dc"); _w.Write(jpeg.Length); _w.Write(jpeg);
        if (jpeg.Length % 2 == 1) _w.Write((byte)0);
    }

    public void Dispose()
    {
        long moviEnd = _w.BaseStream.Position;
        Tag("idx1"); _w.Write(_index.Count * 16);
        foreach (var (offset, size) in _index)
        {
            Tag("00dc"); _w.Write(KeyFrame); _w.Write(offset); _w.Write(size);
        }
        long end = _w.BaseStream.Position;
        Patch(_riffSize, (uint)(end - _riffSize - 4));
        Patch(_moviSize, (uint)(moviEnd - _moviSize - 4));
        Patch(_totalFrames, (uint)_index.Count);
        Patch(_streamLength, (uint)_index.Count);
        Patch(_streamLength + 4, _largest); // suggested buffer size
        _w.Dispose();
    }

    private void WriteHeader()
    {
        Tag("RIFF"); _riffSize = Hole(); Tag("AVI ");
        Tag("LIST"); _w.Write(4 + 64 + 12 + 64 - 8 + 8 + 48); Tag("hdrl");

        Tag("avih"); _w.Write(56);
        _w.Write(1_000_000 / _fps); _w.Write(0); _w.Write(0); _w.Write(HasIndex);
        _totalFrames = Hole();
        _w.Write(0); _w.Write(1); _w.Write(0); _w.Write(_width); _w.Write(_height);
        for (int i = 0; i < 4; i++) _w.Write(0);

        Tag("LIST"); _w.Write(4 + 64 + 48); Tag("strl");
        Tag("strh"); _w.Write(56);
        Tag("vids"); Tag("MJPG"); _w.Write(0); _w.Write(0); _w.Write(0);
        _w.Write(1); _w.Write(_fps); _w.Write(0);
        _streamLength = Hole();
        _w.Write(0); _w.Write(-1); _w.Write(0);
        _w.Write((short)0); _w.Write((short)0); _w.Write((short)_width); _w.Write((short)_height);

        Tag("strf"); _w.Write(40);
        _w.Write(40); _w.Write(_width); _w.Write(_height); _w.Write((short)1); _w.Write((short)24);
        Tag("MJPG"); _w.Write(_width * _height * 3);
        for (int i = 0; i < 4; i++) _w.Write(0);

        Tag("LIST"); _moviSize = Hole(); _moviStart = _w.BaseStream.Position; Tag("movi");
    }

    private void Tag(string s) => _w.Write(Encoding.ASCII.GetBytes(s));

    private long Hole() { long p = _w.BaseStream.Position; _w.Write(0); return p; }

    private void Patch(long position, uint value) { _w.BaseStream.Position = position; _w.Write(value); }
}
