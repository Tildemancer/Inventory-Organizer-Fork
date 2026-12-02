using System;

public static class SlotCornerMask
{
	public static byte[] Build(byte[] alpha, int width, int height, double band, double length, double[] rgb)
	{
		byte[] array = new byte[width * height * 4];
		int num = width;
		int num2 = height;
		int num3 = -1;
		for (int i = 0; i < height; i++)
		{
			for (int j = 0; j < width; j++)
			{
				if (Inside(j, i))
				{
					num = Math.Min(num, j);
					num2 = Math.Min(num2, i);
					num3 = Math.Max(num3, j);
				}
			}
		}
		if (num3 < 0)
		{
			return array;
		}
		int num4 = num3;
		int num5 = num;
		for (int k = num; k <= num3; k++)
		{
			if (Inside(k, num2))
			{
				num4 = Math.Min(num4, k);
				num5 = Math.Max(num5, k);
			}
		}
		double num6 = (double)(num + num3 + 1) / 2.0;
		int num7 = (int)Math.Ceiling(band) + 2;
		for (int l = num2; l < height && (double)(l - num2) < band + 2.0; l++)
		{
			for (int m = num4; m <= num5; m++)
			{
				if (Math.Abs((double)m + 0.5 - num6) > length / 2.0)
				{
					continue;
				}
				byte b = alpha[l * width + m];
				double num10;
				if (b >= 128)
				{
					double num8 = double.MaxValue;
					for (int n = -num7; n <= num7; n++)
					{
						for (int num9 = -num7; num9 <= num7; num9++)
						{
							if (!Inside(m + num9, l + n))
							{
								num8 = Math.Min(num8, Math.Sqrt(num9 * num9 + n * n));
							}
						}
					}
					num10 = Math.Clamp(band - (num8 - 0.5) + 0.5, 0.0, 1.0);
				}
				else
				{
					num10 = (Inside(m, l + 1) ? ((double)(int)b / 255.0) : 0.0);
				}
				if (!(num10 <= 0.0))
				{
					int num11 = (l * width + m) * 4;
					array[num11] = (byte)Math.Round(rgb[2] * num10 * 255.0);
					array[num11 + 1] = (byte)Math.Round(rgb[1] * num10 * 255.0);
					array[num11 + 2] = (byte)Math.Round(rgb[0] * num10 * 255.0);
					array[num11 + 3] = (byte)Math.Round(num10 * 255.0);
				}
			}
		}
		return array;
		bool Inside(int x, int y)
		{
			if (x >= 0 && y >= 0 && x < width && y < height)
			{
				return alpha[y * width + x] >= 128;
			}
			return false;
		}
	}
}
