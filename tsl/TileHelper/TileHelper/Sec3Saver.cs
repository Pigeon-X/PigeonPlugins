using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.Xna.Framework;
using Terraria;

namespace TileHelper;

public static class Sec3Saver
{
	private const int BufferSize = 1048576;

	public static Rectangle Save(ServerContext world, int x, int y, int x2, int y2, string name, string folder)
	{
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Expected Obj, but got Unknown
		//IL_027b: Unknown result type (might be due to invalid IL or missing references)
		if (!Directory.Exists(folder))
		{
			Directory.CreateDirectory(folder);
		}
		using (FileStream stream = File.Create(Path.Combine(folder, name + ".sec3")))
		{
			using GZipStream stream2 = new GZipStream(stream, CompressionMode.Compress);
			using BinaryWriter binaryWriter = new BinaryWriter(new BufferedStream(stream2, 1048576));
			binaryWriter.Write(x2 - x + 1);
			binaryWriter.Write(y2 - y + 1);
			for (int i = x; i <= x2; i++)
			{
				for (int j = y; j <= y2; j++)
				{
#if UTSL
					TileData val = new TileData();
					TileData val2 = world.Main.tile[i, j];
#else
					Tile val = new Tile();
					ITile val2 = WorldMain.tile[i, j];
#endif
					{
						val.sTileHeader = val2.sTileHeader;
						val.bTileHeader = val2.bTileHeader;
						val.bTileHeader2 = val2.bTileHeader2;
						val.bTileHeader3 = val2.bTileHeader3;
						if (val2.active())
						{
							val.type = val2.type;
							if (TileMetadata.TileFrameImportant[val.type])
							{
								val.frameX = val2.frameX;
								val.frameY = val2.frameY;
							}
						}
						val.wall = val2.wall;
						val.liquid = val2.liquid;
					}
					WriteTile(binaryWriter, val);
				}
			}
			List<Sign> list = new List<Sign>();
			for (int k = 0; k < world.Main.sign.Length; k++)
			{
				Sign val3 = world.Main.sign[k];
				if (val3 != null && val3.text != null && x <= val3.x && val3.x <= x2 && y <= val3.y && val3.y <= y2 && world.Main.tile[val3.x, val3.y].active() && TileMetadata.TileSign[world.Main.tile[val3.x, val3.y].type])
				{
					list.Add(val3);
				}
			}
			binaryWriter.Write(list.Count);
			foreach (Sign item in list)
			{
				binaryWriter.Write(item.text);
				binaryWriter.Write(item.x - x);
				binaryWriter.Write(item.y - y);
			}
		}
		return new Rectangle(x, y, x2 - x + 1, y2 - y + 1);
	}

#if UTSL
	private static void WriteTile(BinaryWriter bw, TileData tile)
#else
	private static void WriteTile(BinaryWriter bw, Tile tile)
#endif
	{
		bw.Write(tile.sTileHeader);
		bw.Write(tile.bTileHeader);
		bw.Write(tile.bTileHeader2);
		if (tile.active())
		{
			bw.Write(tile.type);
			if (TileMetadata.TileFrameImportant[tile.type])
			{
				bw.Write(tile.frameX);
				bw.Write(tile.frameY);
			}
		}
		bw.Write(tile.wall);
		bw.Write(tile.liquid);
	}
}
