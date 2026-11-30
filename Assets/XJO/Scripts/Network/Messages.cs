using System;
using System.IO;

// Every message starts with one MsgType byte, then its content (the README has the full list).
// Text goes over TCP, everything else over UDP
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

    // The client also tells the host its last ping, for the host's debug overlay
    public static byte[] Ping(float time, int lastPingMs)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Ping);
        writer.Write(time);
        writer.Write(lastPingMs);
        return stream.ToArray();
    }

    public static byte[] Pong(float time)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = NewMessage(stream, MsgType.Pong);
        writer.Write(time);
        return stream.ToArray();
    }

    static BinaryWriter NewMessage(MemoryStream stream, MsgType type)
    {
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)type);
        return writer;
    }

    // The type, and a reader placed at the start of the content
    public static MsgType Read(byte[] data, out BinaryReader content)
    {
        if (data == null || data.Length < 1) throw new InvalidDataException("empty message");
        content = new BinaryReader(new MemoryStream(data, 1, data.Length - 1));
        return (MsgType)data[0];
    }

    // A lobby message "TYPE:content". False if it cannot be read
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

    // The player list is separated by commas, so a name cannot have any
    public static string CleanName(string name, string fallback)
    {
        name = name.Replace(",", "").Trim();
        if (name == "") return fallback;
        return name;
    }
}
