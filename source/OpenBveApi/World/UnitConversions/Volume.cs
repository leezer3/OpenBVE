//Simplified BSD License (BSD-2-Clause)
//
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

using System.Collections.Generic;

namespace OpenBveApi.World
{
	/// <summary>Available units of volume</summary>
	public enum UnitOfVolume
	{
		/// <summary>Litres</summary>
		Litres,
		/// <summary>Gallons (US)</summary>
		Gallons,
		/// <summary>Meters cubed</summary>
		MetersCubed,
		/// <summary>Feet cubed</summary>
		FeetCubed,
		/// <summary>Inches cubed</summary>
		InchesCubed
	}

	/// <summary>Implements the volume convertor</summary>
	public class VolumeConverter : UnitConverter<UnitOfVolume, double>
	{
		static VolumeConverter()
		{
			BaseUnit = UnitOfVolume.Litres;
			RegisterConversion(UnitOfVolume.Gallons, v => v / 3.78541, v => v * 3.78541);
			RegisterConversion(UnitOfVolume.MetersCubed, v => v / 1000, v => v * 1000);
			RegisterConversion(UnitOfVolume.FeetCubed, v => v / 28.317, v => v * 28.317);
			RegisterConversion(UnitOfVolume.InchesCubed, v => v / 61.024, v => v * 61.024);
			KnownUnits = new Dictionary<string, UnitOfVolume>
			{
				{ "l", UnitOfVolume.Litres }, { "litres", UnitOfVolume.Litres }, { "gal", UnitOfVolume.Gallons }, { "gals", UnitOfVolume.Gallons }, { "gallons", UnitOfVolume.Gallons }, 
				{"m3", UnitOfVolume.MetersCubed}, {"meterscubed", UnitOfVolume.MetersCubed}, {"ft^3", UnitOfVolume.FeetCubed}, { "* ( ft^3 )", UnitOfVolume.FeetCubed}, { "* ( in^3 )", UnitOfVolume.InchesCubed}
			};
		}

		/// <summary>Contains the known units</summary>
		public static Dictionary<string, UnitOfVolume> KnownUnits;
	}
}
