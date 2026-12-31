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
using TrainManager.Handles;
using TrainManager.Motor;

namespace TrainManager.SteamEngine
{
	public class Firebox : AbstractComponent
	{
		/// <summary>The maximum fuel level in the firebox</summary>
		public readonly double MaxFuelLevel;
		/// <summary>The ideal fuel level in the firebox</summary>
		private readonly double IdealFuelLevel;
		/// <summary>The modifier for blast effect</summary>
		private readonly double BlastEffectModifier;
		/// <summary>The current firebox temperature in °C</summary>
		public double Temperature;
		/// <summary>The current fuel level in the firebox</summary>
		public double FuelLevel;
		/// <summary>The state of the firebox door</summary>
		public double DoorState;
		/// <summary>The base mass of one shovel of coal</summary>
		public readonly double ShovelMass;
		/// <summary>The specific heat value for the fuel</summary>
		public readonly double SpecificHeat;
		/// <summary>The ambient temperature value of the fuel in °C</summary>
		public const double AmbientTemp = 20;
		/// <summary>Combustion temperature for the fuel in °C</summary>
		public readonly double CombustionTemp;
		/// <summary>The time taken for the current fuel to completely burn</summary>
		private readonly double BurnTime;
		/// <summary>The current heat output ratio</summary>
		public double HeatOutput => (FuelLevel / IdealFuelLevel) * (Temperature / CombustionTemp);
		/// <summary>The fuel used</summary>
		public readonly FireboxFuel CurrentFuel;
		
		private bool doorOpenPressed;

		private bool doorClosePressed;
		/// <summary>Stores the current base burn rate for the firebox</summary>
		/// <remarks>Updated whenever fuel is added to the fire</remarks>
		private double burnRate;

		public Firebox(TractionModel engine, FireboxFuel fuel, double maxFuelLevel, double shovelMass, double blastEffectModifier, double currentFuelLevel, double idealFuelLevel,
			double currentTemperature) : base(engine)
		{
			CurrentFuel = fuel;
			SpecificHeat = FuelTable.Values[CurrentFuel].SpecificHeat;
			CombustionTemp = FuelTable.Values[CurrentFuel].CombustionTemperature;
			BurnTime = FuelTable.Values[fuel].BurnTime;
			MaxFuelLevel = maxFuelLevel;
			FuelLevel = currentFuelLevel;
			IdealFuelLevel = idealFuelLevel;
			Temperature = currentTemperature;
			DoorState = 1; // fully open
			doorOpenPressed = false;
			doorClosePressed = false;
			ShovelMass = shovelMass;
			burnRate = FuelLevel / BurnTime;
			BlastEffectModifier = blastEffectModifier;
		}

		public override void Update(double timeElapsed)
		{
			if (doorOpenPressed)
			{
				DoorState += timeElapsed;
			}

			if (doorClosePressed)
			{
				DoorState -= timeElapsed;
			}

			DoorState = Math.Min(Math.Max(DoorState, 0), 1.0);

			double efficiencyModifier;

			// Blast effect: best efficiency and combustion when at max cutoff / throttle
			if (baseEngine.BaseCar.baseTrain.Handles.Reverser is Cutoff cutoff)
			{
				efficiencyModifier = cutoff.Ratio;
			}
			else
			{
				efficiencyModifier = 1.0;
			}

			// blast effect from regulator causes draft through firebox doors
			efficiencyModifier *= baseEngine.BaseCar.baseTrain.Handles.Power.Actual / (double)baseEngine.BaseCar.baseTrain.Handles.Power.MaximumDriverNotch * DoorState;
			
			if (BlastEffectModifier > 0)
			{
				// apply blast effect modifier if set
				efficiencyModifier *= BlastEffectModifier;
			}
			else
			{
				// otherwise efficiency is full (no blast effect)
				efficiencyModifier = 1.0;
			}

			// assume that combustion is at approx 50% efficiency minimum
			efficiencyModifier = Math.Max(0.5, efficiencyModifier);

			if (baseEngine.Components.TryGetTypedValue(EngineComponent.Blowers, out Blowers blowers) && blowers.Active)
			{
				efficiencyModifier = Math.Max(efficiencyModifier, blowers.EfficiencyModifier);
			}


			// Some figure fudging: coal will take ~30 minutes to get to full combustion temperature
			// thus an increase of ~0.544c per second in overall fire temp when below max
			if (Temperature < CombustionTemp)
			{
				Temperature += 0.544 * efficiencyModifier * timeElapsed;
			}

			double finalBurnRate = burnRate;
			
			FuelLevel -= finalBurnRate * efficiencyModifier * timeElapsed;

			if (baseEngine.BaseCar.baseTrain.AI != null || Automatic == true)
			{
				// Add fuel
				if (CurrentFuel != FireboxFuel.Oil)
				{
					// assume that oil can add essentially instantly
					if (FuelLevel < IdealFuelLevel)
					{
						ControlDown(Translations.Command.AddFuel);
					}
				}
				else
				{
					if (TrainManagerBase.currentHost.InGameTime - LastActivationTime > 10)
					{
						ControlDown(Translations.Command.AddFuel);
						LastActivationTime = TrainManagerBase.currentHost.InGameTime;
					}
				}


			}
		}

		public override void ControlDown(Translations.Command command)
		{
			switch (command)
			{
				case Translations.Command.FireboxDoorOpen:
					doorOpenPressed = true;
					break;
				case Translations.Command.FireboxDoorClose:
					doorClosePressed = true;
					break;
				case Translations.Command.AddFuel:
					if (FuelLevel < MaxFuelLevel)
					{
						// one shovel per keypress, but use a little randomisation for the mass
						double fuelAdded = ShovelMass * (TrainManagerBase.currentHost.Random.Next(9, 11) / 10.0);
						// ReSharper disable once CompareOfFloatsByEqualityOperator
						if (BurnTime == 1.0)
						{
							// instant burn gets to temperature, e.g. oil
							Temperature = CombustionTemp;
						}
						else
						{
							Temperature = (Temperature * (FuelLevel * SpecificHeat) - AmbientTemp * (fuelAdded * SpecificHeat)) / (FuelLevel * fuelAdded * SpecificHeat * SpecificHeat);
						}
							
						FuelLevel += fuelAdded;

						if (baseEngine is TenderEngine tenderEngine)
						{
							tenderEngine.Tender.FuelTank.CurrentLevel -= fuelAdded;
						}
						else if (baseEngine is TankEngine tankEngine)
						{
							tankEngine.FuelTank.CurrentLevel -= fuelAdded;
						}

						FuelLevel = Math.Min(FuelLevel, MaxFuelLevel);
						// we assume 1 / BurnTime of the fire mass burns per second
						burnRate = FuelLevel / BurnTime;
					}
					break;
				case Translations.Command.AutomaticFireman:
					PlayerAutomatic = !PlayerAutomatic;
					break;
			}
		}

		public override void ControlUp(Translations.Command command)
		{
			switch (command)
			{
				case Translations.Command.FireboxDoorOpen:
					doorOpenPressed = false;
					break;
				case Translations.Command.FireboxDoorClose:
					doorClosePressed = false;
					break;
			}
		}
	}
}
