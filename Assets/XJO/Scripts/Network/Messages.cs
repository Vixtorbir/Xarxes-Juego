using System;
using System.IO;

public static class Messages
{
    public static byte[] Text(string text)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Text);
        writer.Write(text);
        return stream.ToArray();
    }

    public static byte[] Transform(TransformDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Transform);
        Serializer.Write(writer, dto);
        return stream.ToArray();
    }

    public static byte[] Shoot(ShootDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Shoot);
        Serializer.Write(writer, dto);
        return stream.ToArray();
    }

    public static byte[] Hit(int victimId)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Hit);
        writer.Write(victimId);
        return stream.ToArray();
    }

    public static byte[] Kill(int killerId, int victimId)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Kill);
        writer.Write(killerId);
        writer.Write(victimId);
        return stream.ToArray();
    }

    public static byte[] Hello(int playerId, int token)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Hello);
        writer.Write(playerId);
        writer.Write(token);
        return stream.ToArray();
    }

    public static byte[] Welcome(WelcomeDTO dto)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Welcome);
        Serializer.Write(writer, dto);
        return stream.ToArray();
    }

    static BinaryWriter NewMessage(MemoryStream stream, MsgType type)
    {
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)type);
        return writer;
    }

    public static MsgType Read(byte[] data, out BinaryReader content)
    {
        if (data == null || data.Length < 1) throw new InvalidDataException("empty message");
        content = new BinaryReader(new MemoryStream(data, 1, data.Length - 1));
        return (MsgType)data[0];
    }

    public static bool TryReadCommand(byte[] data, out string type, out string content)
    {
        type = null;
        content = null;
        try
        {
            BinaryReader reader;
            if (Read(data, out reader) != MsgType.Text) return false;
            string text = reader.ReadString();

            int separator = text.IndexOf(':');
            if (separator < 0) return false;
            type = text.Substring(0, separator);
            content = text.Substring(separator + 1);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string CleanName(string name, string fallback)
    {
        name = name.Replace(",", "").Trim();
        if (name == "") return fallback;
        return name;
    }
}
