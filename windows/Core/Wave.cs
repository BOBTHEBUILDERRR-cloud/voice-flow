namespace VoiceFlow;

/// <summary>Reads and writes simple WAV files as mono samples between -1 and 1.</summary>
public static class Wave
{
    public static (float[] Samples, int Rate) Read(byte[] wav)
    {
        int rate = 0, channels = 1, bits = 16, format = 1;
        for (int at = 12; at + 8 <= wav.Length;)
        {
            var id = System.Text.Encoding.ASCII.GetString(wav, at, 4);
            int size = BitConverter.ToInt32(wav, at + 4), body = at + 8;
            if (size < 0 || body + size > wav.Length) size = wav.Length - body;
            if (id == "fmt ")
            {
                format = BitConverter.ToInt16(wav, body);
                channels = BitConverter.ToInt16(wav, body + 2);
                rate = BitConverter.ToInt32(wav, body + 4);
                bits = BitConverter.ToInt16(wav, body + 14);
                if (format == -2) format = BitConverter.ToInt16(wav, body + 24);
            }
            else if (id == "data")
            {
                int step = bits / 8;
                var samples = new float[size / (step * channels)];
                for (int i = 0; i < samples.Length; i++)
                {
                    float sum = 0;
                    for (int c = 0; c < channels; c++)
                    {
                        int p = body + (i * channels + c) * step;
                        sum += (format, bits) switch
                        {
                            (1, 16) => BitConverter.ToInt16(wav, p) / 32768f,
                            (1, 24) => ((wav[p] << 8 | wav[p + 1] << 16 | wav[p + 2] << 24) >> 8) / 8388608f,
                            (1, 32) => BitConverter.ToInt32(wav, p) / 2147483648f,
                            (3, 32) => BitConverter.ToSingle(wav, p),
                            _ => throw new IOException("This kind of sound file isn't supported."),
                        };
                    }
                    samples[i] = sum / channels;
                }
                return (samples, rate);
            }
            at = body + size + (size & 1);
        }
        throw new IOException("This isn't a sound file.");
    }

    public static byte[] Write(float[] samples, int rate)
    {
        var bytes = new MemoryStream();
        using var w = new BinaryWriter(bytes);
        w.Write("RIFF"u8); w.Write(36 + samples.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(samples.Length * 2);
        foreach (var x in samples) w.Write((short)(Math.Clamp(x, -1, 1) * 32767));
        return bytes.ToArray();
    }
}
