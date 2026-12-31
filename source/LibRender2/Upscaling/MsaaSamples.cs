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
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
//ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using OpenBveApi.Graphics;
using OpenBveApi;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;
using System;

namespace LibRender2.Upscaling
{
	/// <summary>
	/// Resolves the current MSAA option to a sample count supported by the driver.
	/// Shared by the upscaler and native MSAA targets so both follow runtime changes.
	/// </summary>
	internal static class MsaaSamples
	{
		internal static int Current(BaseOptions options)
		{
			int requested = MsaaLevels.Snap(options.AntiAliasingLevel);
			if (requested <= 1)
			{
				return 0;
			}

			try
			{
				int maximum = SilkGl.Context.GetInteger((GetPName)GLEnum.MaxSamples);
				if (maximum > 0)
				{
					requested = Math.Min(requested, maximum);
				}
			}
			catch
			{
				// Assume the requested count is valid when the query is unavailable
			}

			return requested;
		}
	}
}
