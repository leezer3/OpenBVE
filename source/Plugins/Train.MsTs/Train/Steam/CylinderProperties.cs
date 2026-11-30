//Copyright (c) 2025, Christopher Lees, The OpenBVE Project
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

using OpenBveApi.Motor;
using TrainManager.Motor;
using TrainManager.SteamEngine;

namespace Train.MsTs
{
	internal class CylinderProperties
	{
		internal double StrokeLength;

		internal double Diameter;

		internal int TotalNumber;

		internal double Volume;

		internal CylinderProperties()
		{
			TotalNumber = 1;
			Diameter = 0.485;
			StrokeLength = 0.65;
			Volume = -1;
		}

		internal void Create(TractionModel model)
		{
			// NOTE: MSTS-Damflokomotive.de.doc - NumCylinders and CylinderVolume are not compatible
			//       Keep diameter and stroke length (if set) so we can use a value approaching OK in other stuff
			// ReSharper disable once CompareOfFloatsByEqualityOperator
			if (Volume != -1)
			{
				model.Components.Add(EngineComponent.CylinderChest, new CylinderChest(model, Diameter, StrokeLength, Volume, TotalNumber));
			}
			else
			{
				model.Components.Add(EngineComponent.CylinderChest, new CylinderChest(model, Diameter, StrokeLength, TotalNumber));
			}
				
		}
	}
}
