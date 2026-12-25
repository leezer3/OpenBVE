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

using OpenBveApi;
using OpenBveApi.Interface;
using OpenBveApi.Motor;
using TrainManager.SteamEngine;

namespace TrainManager.Motor
{
	public class Blowers : AbstractComponent
	{
		/// <summary>The steam used by the blowers in kg/s</summary>
		public readonly double SteamUsage;
		/// <summary>The efficiency modifier used when the blowers are active</summary>
		/// <remarks>Range from 0 (no effect) to 1 (full blast effect)</remarks>
		public readonly double EfficiencyModifier;

		public Blowers(TractionModel engine, double steamUsage, double efficiencyModifier) : base(engine)
		{
			SteamUsage = steamUsage;
			EfficiencyModifier = efficiencyModifier;
		}

		public override void ControlDown(Translations.Command command)
		{
			switch (command)
			{
				case Translations.Command.Blowers:
					if (Active)
					{
						DeactivationSound?.Play(baseEngine.BaseCar, false);
					}
					else
					{
						ActivationSound?.Play(baseEngine.BaseCar, false);
					}

					Active = !Active;
					break;
				case Translations.Command.AutomaticFireman:
					PlayerAutomatic = !PlayerAutomatic;
					break;
			}
		}
		
		public override void Update(double timeElapsed)
		{
			baseEngine.Components.TryGetTypedValue(EngineComponent.Boiler, out Boiler boiler);
			baseEngine.Components.TryGetTypedValue(EngineComponent.CylinderChest, out CylinderChest cylinderChest);

			if (Active)
			{
				if (!ActivationSound.IsPlaying)
				{
					LoopSound?.Play(baseEngine.BaseCar, true);
				}
				boiler.CurrentSteamMass -= SteamUsage * timeElapsed;
			}

			if (Automatic == true && TrainManagerBase.currentHost.InGameTime - LastActivationTime > 10)
			{
				if ((boiler.CurrentOutput < cylinderChest.SteamMassFlow && boiler.CurrentPressure < boiler.MaxPressure * 0.75) || boiler.CurrentPressure < boiler.MaxPressure * 0.6)
				{
					if (Active == false)
					{
						ControlDown(Translations.Command.Blowers);
					}
				}
				else
				{
					if (Active == true)
					{
						ControlDown(Translations.Command.Blowers);
					}
				}

				LastActivationTime = TrainManagerBase.currentHost.InGameTime;
			}
		}
	}
}
