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

using OpenBveApi.Interface;
using SoundManager;

namespace TrainManager.Motor
{
    public abstract class AbstractComponent
    {
		/// <summary>Holds a reference to the base engine</summary>
	    internal TractionModel baseEngine;
		/// <summary>Whether the component operates automatically at all times</summary>
	    private readonly bool AutomaticOperation;
		/// <summary>Whether the player has set this component to operate automatically</summary>
	    public bool PlayerAutomatic;
		/// <summary>Whether the component is currently operating / active</summary>
	    public bool Active;
		/// <summary>The sound played when the component becomes active</summary>
	    public CarSound ActivationSound;
		/// <summary>The sound played when the component becomes inactive</summary>
	    public CarSound DeactivationSound;
		/// <summary>The loop sound played whilst the component is active</summary>
	    public CarSound LoopSound;
		/// <summary>The last time the component was activated</summary>
	    public double LastActivationTime;

	    /// <summary>Whether the component is currently operating automatically</summary>
	    /// <remarks>Returns true if the component operates automatically, or the player has set it to automatic operation</remarks>
	    public bool Automatic => PlayerAutomatic || AutomaticOperation || baseEngine.BaseCar.baseTrain.AI != null;

		protected AbstractComponent(TractionModel engine, bool automaticOperation)
	    {
			baseEngine = engine;
			AutomaticOperation = automaticOperation;
	    }

	    protected AbstractComponent(TractionModel engine)
	    {
			baseEngine = engine;
			AutomaticOperation = false;
	    }

	    public virtual void Update(double timeElapsed)
	    {
	    }

	    /// <summary>Called when a control is raised</summary>
	    /// <param name="Control">The control</param>
	    public virtual void ControlUp(Translations.Command Control)
	    {
	    }

	    /// <summary>Called when a control is pressed</summary>
	    /// <param name="Control">The control</param>
	    public virtual void ControlDown(Translations.Command Control)
	    {
	    }
	}
}
