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

using System;
using OpenBveApi;
using OpenBveApi.Interface;
using OpenBveApi.Motor;
using TrainManager.Motor;

namespace TrainManager.SteamEngine
{

	public abstract class Injector : AbstractComponent
	{
		/// <summary>The diameter of the injector cone in mm</summary>
		internal readonly double Diameter;

		/// <summary>The minimum boiler pressure at which the injector can operate</summary>
		internal readonly double minimumBoilerPressure;

		internal readonly double minimumBoilerWaterLevel;

		internal readonly double maximumBoilerWaterLevel;

		protected Injector(TractionModel engine, double coneDiameter, double minBoilerPressure, double minWaterLevel, double maxWaterLevel) : base (engine)
		{
			Diameter = coneDiameter;
			minimumBoilerPressure = minBoilerPressure;
			minimumBoilerWaterLevel = minWaterLevel;
			maximumBoilerWaterLevel = maxWaterLevel;
		}

		/// <summary>The current water flow rate in L / s</summary>
		public double WaterFlowRate;
	}
	public class LiveSteamInjector : Injector
	{

		public LiveSteamInjector(TractionModel engine, double coneDiameter, double minBoilerPressure, double minWaterLevel, double maxWaterLevel) : base(engine, coneDiameter, minBoilerPressure, minWaterLevel, maxWaterLevel)
		{
		}


		public override void Update(double timeElapsed)
		{
			baseEngine.Components.TryGetTypedValue(EngineComponent.Boiler, out Boiler boiler);
			if (Active)
			{
				if (boiler.CurrentPressure < minimumBoilerPressure || boiler.WaterLevel < minimumBoilerWaterLevel ||
				    boiler.WaterLevel > Boiler.Volume * maximumBoilerWaterLevel)
				{
					// Can't inject if below minimum pressure in the boiler, or above max water level
					WaterFlowRate = 0;
					return;
				}

				// https://web.archive.org/web/20260903094113/https://www.firgelliauto.com/blogs/mechanisms/standard-injector
				// feed water delivery rate
				// mw = K × At × √(2 × ρs × Ps) × (hs − hd) / (hd − hw)

				// first calculate steam mass jet flow
				// ms = K × At × √(2 × ρs × Ps)
				double bp = boiler.CurrentPressure * 703.0695796402; // psi to kg/m3
				double steamMassFlow = SteamTable.DischargeCoefficient * 1.96 * Math.Pow(Diameter, -5) * Math.Sqrt(2 * bp * SteamTable.GetSteamDensity(boiler.CurrentPressure));
				// apply enthalpy balance
				// mw = ms × (hs − hd) / (hd − hw)
				WaterFlowRate = steamMassFlow * (SteamTable.SteamEnthalpyNominal - SteamTable.InjectorWaterEnthalpyNominal) / (SteamTable.GetSteamEnthalpy(boiler.CurrentPressure) - SteamTable.InjectorWaterEnthalpyNominal);

				boiler.WaterLevel += WaterFlowRate * timeElapsed;
				boiler.CurrentSteamMass -= steamMassFlow * timeElapsed;

				if (baseEngine is TenderEngine tenderEngine)
				{
					tenderEngine.Tender.WaterLevel -= WaterFlowRate * timeElapsed;
				}
				else if(baseEngine is TankEngine tankEngine)
				{
					tankEngine.TankWaterLevel -= WaterFlowRate * timeElapsed;
				}
				LoopSound?.Play(baseEngine.BaseCar, true);
			}
			else
			{
				WaterFlowRate = 0;
				LoopSound?.Stop();
			}

			if (Automatic == true && TrainManagerBase.currentHost.InGameTime - LastActivationTime > 10)
			{
				if (boiler.WaterLevel < Boiler.IdealWaterLevel * 0.75)
				{
					if (Active == false)
					{
						ControlDown(Translations.Command.LiveSteamInjector);
					}
				}
				else
				{
					if (Active == true)
					{
						ControlDown(Translations.Command.LiveSteamInjector);
					}
				}
				LastActivationTime = TrainManagerBase.currentHost.InGameTime;
			}
		}

		public override void ControlDown(Translations.Command command)
		{
			switch (command)
			{
				case Translations.Command.LiveSteamInjector:
					Active = !Active;
					if (Active)
					{
						ActivationSound?.Play(baseEngine.BaseCar, false);
					}
					else
					{
						DeactivationSound?.Play(baseEngine.BaseCar, false);
					}
					break;
				case Translations.Command.AutomaticFireman:
					PlayerAutomatic = !PlayerAutomatic;
					break;
			}
		}
	}

	public class ExhaustSteamInjector : Injector
	{
		public ExhaustSteamInjector(TractionModel engine, double coneDiameter, double minBoilerPressure, double minWaterLevel, double maxWaterLevel) : base(engine, coneDiameter, minBoilerPressure, minWaterLevel, maxWaterLevel)
		{
		}


		public override void Update(double timeElapsed)
		{
			baseEngine.Components.TryGetTypedValue(EngineComponent.Boiler, out Boiler boiler);
			baseEngine.Components.TryGetTypedValue(EngineComponent.CylinderChest, out CylinderChest cylinders);
			if (Active)
			{
				if (boiler.CurrentPressure < minimumBoilerPressure || boiler.WaterLevel < minimumBoilerWaterLevel ||
				    boiler.WaterLevel > maximumBoilerWaterLevel || Diameter == 0 || baseEngine.BaseCar.baseTrain.Handles.Power.Actual == 0)
				{
					// Can't inject if below minimum pressure in the boiler, or above max water level
					WaterFlowRate = 0;
					return;
				}

				// https://web.archive.org/web/20260903094113/https://www.firgelliauto.com/blogs/mechanisms/standard-injector
				// feed water delivery rate
				// mw = K × At × √(2 × ρs × Ps) × (hs − hd) / (hd − hw)

				// first calculate steam mass jet flow
				// ṁs = K × At × √(2 × ρs × Ps)
				double bp = boiler.CurrentPressure * 703.0695796402; // psi to kg/m3
				double steamMassFlow = SteamTable.DischargeCoefficient * 1.96 * Math.Pow(Diameter, -5) * Math.Sqrt(2 * bp * SteamTable.GetSteamDensity(boiler.CurrentPressure));

				steamMassFlow = Math.Min(steamMassFlow, cylinders.SteamMassFlow * cylinders.TotalNumber);
				if (steamMassFlow == 0)
				{
					WaterFlowRate = 0;
					return;
				}

				// apply enthalpy balance
				// mw = ms × (hs − hd) / (hd − hw)
				WaterFlowRate = steamMassFlow * (SteamTable.SteamEnthalpyNominal - SteamTable.InjectorWaterEnthalpyNominal) / (SteamTable.GetSteamEnthalpy(boiler.CurrentPressure) - SteamTable.InjectorWaterEnthalpyNominal);

				boiler.WaterLevel += WaterFlowRate * timeElapsed;
				LoopSound?.Play(baseEngine.BaseCar, true);
			}
			else
			{
				WaterFlowRate = 0;
				LoopSound?.Stop();
			}

			if (Automatic == true && TrainManagerBase.currentHost.InGameTime - LastActivationTime > 10)
			{
				if (boiler.WaterLevel < Boiler.IdealWaterLevel * 0.75 && baseEngine.BaseCar.baseTrain.Handles.Power.Actual > 0)
				{
					if (Active == false)
					{
						ControlDown(Translations.Command.ExhaustSteamInjector);
					}
				}
				else
				{
					if (Active == true)
					{
						ControlDown(Translations.Command.ExhaustSteamInjector);
					}
				}
				LastActivationTime = TrainManagerBase.currentHost.InGameTime;
			}
		}

		public override void ControlDown(Translations.Command command)
		{
			switch (command)
			{
				case Translations.Command.ExhaustSteamInjector:
					Active = !Active;
					if (Active)
					{
						ActivationSound?.Play(baseEngine.BaseCar, false);
					}
					else
					{
						DeactivationSound?.Play(baseEngine.BaseCar, false);
					}

					break;
				case Translations.Command.AutomaticFireman:
					PlayerAutomatic = !PlayerAutomatic;
					break;
			}
		}
	}
}

