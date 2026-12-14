using System.IO;

public static class Serializer
{
    public static void Write(BinaryWriter writer, PlayerInput input)
    {
        writer.Write(input.number);
        writer.Write(input.x);
        writer.Write(input.z);
        writer.Write(input.rotationY);
    }

    public static PlayerInput ReadPlayerInput(BinaryReader reader)
    {
        PlayerInput input = new PlayerInput();
        input.number = reader.ReadInt32();
        input.x = reader.ReadSingle();
        input.z = reader.ReadSingle();
        input.rotationY = reader.ReadSingle();
        return input;
    }

    public static void Write(BinaryWriter writer, ShootDTO dto)
    {
        writer.Write(dto.playerId);
        writer.Write(dto.time);
        writer.Write(dto.tick);
        writer.Write(dto.x);
        writer.Write(dto.y);
        writer.Write(dto.z);
        writer.Write(dto.dirX);
        writer.Write(dto.dirZ);
    }

    public static ShootDTO ReadShootDTO(BinaryReader reader)
    {
        ShootDTO dto = new ShootDTO();
        dto.playerId = reader.ReadInt32();
        dto.time = reader.ReadSingle();
        dto.tick = reader.ReadSingle();
        dto.x = reader.ReadSingle();
        dto.y = reader.ReadSingle();
        dto.z = reader.ReadSingle();
        dto.dirX = reader.ReadSingle();
        dto.dirZ = reader.ReadSingle();
        return dto;
    }

    public static void Write(BinaryWriter writer, WelcomeDTO dto)
    {
        writer.Write(dto.playerId);
        writer.Write(dto.objectId);
    }

    public static WelcomeDTO ReadWelcomeDTO(BinaryReader reader)
    {
        WelcomeDTO dto = new WelcomeDTO();
        dto.playerId = reader.ReadInt32();
        dto.objectId = reader.ReadInt32();
        return dto;
    }
}
