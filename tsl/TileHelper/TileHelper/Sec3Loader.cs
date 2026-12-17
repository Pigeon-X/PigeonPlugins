using System;
using System.IO;
using System.IO.Compression;
using Terraria;

namespace TileHelper;

public static class Sec3Loader
{
	private const int BufferSize = 1048576;

	private const long MaxTiles = 67108864L;

	public static Sec3Buffer Load(string path)
	{
		//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Expected Obj, but got Unknown
		if (!File.Exists(path))
		{
			throw new FileNotFoundException(".sec3 文件不存在", path);
		}
		bool flag = path.EndsWith(".secl", StringComparison.OrdinalIgnoreCase);
		using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		using GZipStream stream2 = new GZipStream(stream, CompressionMode.Decompress);
		using BinaryReader binaryReader = new BinaryReader(new BufferedStream(stream2, 1048576));
		int num = binaryReader.ReadInt32();
		int num2 = binaryReader.ReadInt32();
		if (num <= 0 || num2 <= 0 || (long)num * (long)num2 > 67108864)
		{
			throw new InvalidDataException($"区域尺寸异常: {num}x{num2}");
		}
		Sec3Buffer sec3Buffer = new Sec3Buffer
		{
			Width = num,
			Height = num2,
#if UTSL
			Tiles = new TileData[num * num2]
#else
			Tiles = new Tile[num * num2]
#endif
		};
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < num2; j++)
			{
#if UTSL
				TileData val = new TileData();
#else
				Tile val = new Tile();
#endif
				val.sTileHeader = binaryReader.ReadUInt16();
				val.bTileHeader = binaryReader.ReadByte();
				val.bTileHeader2 = binaryReader.ReadByte();
				if (val.active())
				{
					val.type = binaryReader.ReadUInt16();
					if (val.type < TileMetadata.TileFrameImportant.Length && TileMetadata.TileFrameImportant[val.type])
					{
						val.frameX = binaryReader.ReadInt16();
						val.frameY = binaryReader.ReadInt16();
					}
				}
				val.wall = (flag ? binaryReader.ReadByte() : binaryReader.ReadUInt16());
				val.liquid = binaryReader.ReadByte();
				sec3Buffer.Tiles[i * num2 + j] = val;
			}
		}
		if (!flag)
		{
			int num3 = binaryReader.ReadInt32();
			if (num3 < 0 || num3 > 100000)
			{
				throw new InvalidDataException($"牌子数量异常: {num3}");
			}
			for (int k = 0; k < num3; k++)
			{
				sec3Buffer.Signs.Add(new Sec3Sign
				{
					Text = binaryReader.ReadString(),
					X = binaryReader.ReadInt32(),
					Y = binaryReader.ReadInt32()
				});
			}
		}
		return sec3Buffer;
	}

	public static void Info(string path, out int width, out int height)
	{
		using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		using GZipStream stream2 = new GZipStream(stream, CompressionMode.Decompress);
		using BinaryReader binaryReader = new BinaryReader(new BufferedStream(stream2, 1048576));
		width = binaryReader.ReadInt32();
		height = binaryReader.ReadInt32();
	}
}
