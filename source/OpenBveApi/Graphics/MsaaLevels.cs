//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2025, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using System;

namespace OpenBveApi.Graphics
{
	/// <summary>Common MSAA sample counts shared by the options UI and the in-game menu</summary>
	public static class MsaaLevels
	{
		/// <summary>Supported MSAA sample counts</summary>
		public static readonly int[] Values = { 0, 2, 4, 8 };

		/// <summary>Display labels for the sample counts in Values</summary>
		public static readonly string[] Labels = { "Off", "2x", "4x", "8x" };

		/// <summary>Converts a stored sample count to a UI index, snapping invalid values</summary>
		public static int ToIndex(int level)
		{
			return Array.IndexOf(Values, Snap(level));
		}

		/// <summary>Converts a UI index to a stored sample count</summary>
		public static int FromIndex(int index)
		{
			return index >= 0 && index < Values.Length ? Values[index] : Values[0];
		}

		/// <summary>Snaps an arbitrary stored value to the nearest supported sample count</summary>
		public static int Snap(int level)
		{
			int best = Values[0];
			int bestDistance = int.MaxValue;
			for (int i = 0; i < Values.Length; i++)
			{
				int distance = System.Math.Abs(Values[i] - level);
				if (distance < bestDistance)
				{
					bestDistance = distance;
					best = Values[i];
				}
			}
			return best;
		}
	}
}
