using System.Collections.Generic;
using System.Linq;
using LibRender2;
using LibRender2.Trains;
using OpenBveApi.Interface;
using OpenBveApi.Objects;
using OpenBveApi.Runtime;
using Silk.NET.OpenGL;
using TrainManager.Car;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve.Graphics.Renderers
{
    internal class Touch
    {
        private readonly NewRenderer renderer;
        private readonly List<ObjectState> touchableObject;
        private readonly FrameBufferObject fbo;
        private ObjectState prePickedObject;

        internal Touch(NewRenderer renderer)
        {
            this.renderer = renderer;
            touchableObject = new List<ObjectState>();
            fbo = new FrameBufferObject();
            fbo.Bind();
            fbo.SetTextureBuffer(FrameBufferObject.TargetBuffer.Color, InternalFormat.R32f, PixelFormat.Red, PixelType.Float, renderer.Screen.Width, renderer.Screen.Height);
            fbo.DrawBuffers(new[] { DrawBufferMode.ColorAttachment0 });
            fbo.UnBind();
        }

        internal void UpdateViewport()
        {
            // Called during viewport changes. The scenery pass rebinds the active
            // offscreen scene target afterwards via RebindSceneTarget() (a no-op when
            // the scene phase is inactive, e.g. for the native-resolution cab pass).
            fbo.Bind();
            fbo.SetTextureBuffer(FrameBufferObject.TargetBuffer.Color, InternalFormat.R32f, PixelFormat.Red, PixelType.Float, renderer.Screen.Width, renderer.Screen.Height);
            fbo.DrawBuffers(new[] { DrawBufferMode.ColorAttachment0 });
            fbo.UnBind();
            renderer.RebindSceneTarget();
        }

        private void ShowObject(ObjectState state)
        {
            touchableObject.Add(state);
        }

        private void PreRender()
        {
            touchableObject.Clear();

            if (!Loading.SimulationSetup || TrainManager.PlayerTrain == null)
            {
                return;
            }

            CarBase Car = TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar];

            if (renderer.Camera.CurrentMode != CameraViewMode.Interior && renderer.Camera.CurrentMode != CameraViewMode.InteriorLookAhead || !Car.CarSections.ContainsKey(CarSectionType.Interior))
            {
                return;
            }

            
            int add = Car.CarSections[CarSectionType.Interior].CurrentAdditionalGroup + 1;

            if (add >= Car.CarSections[CarSectionType.Interior].Groups.Length)
            {
                return;
            }

            TouchElement[] TouchElements = Car.CarSections[CarSectionType.Interior].Groups[add].TouchElements;

            if (TouchElements == null)
            {
                return;
            }

            foreach (TouchElement element in TouchElements)
            {
                ShowObject(element.Element.internalObject);
            }
        }

        internal void RenderScene()
        {
            PreRender();

            if (!touchableObject.Any())
            {
                //Drop out early if the pre-render process reveals no available touch faces for a minor boost
                return;
            }

            renderer.ResetOpenGlState();

            fbo.Bind();
            LibRender2.SilkNet.SilkGl.Context?.ClearColor(0.0f, 0.0f, 0.0f, 0.0f);
            LibRender2.SilkNet.SilkGl.Context?.Clear(Silk.NET.OpenGL.ClearBufferMask.ColorBufferBit | Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);
            renderer.pickingShader.Activate();
            renderer.pickingShader.SetCurrentProjectionMatrix(renderer.CurrentProjectionMatrix);

            for (int i = 0; i < touchableObject.Count; i++)
            {
                renderer.pickingShader.SetObjectIndex(i + 1);

                foreach (MeshFace face in touchableObject[i].Prototype.Mesh.Faces)
                {
                    renderer.RenderFace(renderer.pickingShader, touchableObject[i], face);
                }
            }

            //Must deactivate and unbind here
            renderer.pickingShader.Deactivate();
            fbo.UnBind();
            renderer.RebindSceneTarget();

            // for debug
            if (renderer.DebugTouchMode)
            {
                LibRender2.SilkNet.SilkGl.Context?.DepthMask(false);
                LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);

                renderer.DefaultShader.Activate();
                renderer.ResetShader(renderer.DefaultShader);
                renderer.DefaultShader.SetCurrentProjectionMatrix(renderer.CurrentProjectionMatrix);

                foreach (ObjectState objectState in touchableObject)
                {
                    foreach (MeshFace face in objectState.Prototype.Mesh.Faces)
                    {
                        renderer.RenderFace(renderer.DefaultShader, objectState, face, true);
                    }
                }
                renderer.DefaultShader.Deactivate();
            }
        }

        private ObjectState ParseFBO(Vector2 point, int deltaX, int deltaY)
        {
            Vector2 topLeft = point - new Vector2(deltaX, deltaY) / 2.0f;
            float[,] objectIndices = new float[deltaX, deltaY];

            fbo.Bind();
            Silk.NET.OpenGL.GL gl = LibRender2.SilkNet.SilkGl.Context;
            if (gl != null)
            {
                gl.ReadBuffer(Silk.NET.OpenGL.ReadBufferMode.ColorAttachment0);
                unsafe
                {
                    fixed (float* pin = objectIndices)
                    {
                        gl.ReadPixels((int)topLeft.X, renderer.Screen.Height - (int)topLeft.Y, (uint)deltaX, (uint)deltaY, (Silk.NET.OpenGL.GLEnum)(int)Silk.NET.OpenGL.PixelFormat.Red, (Silk.NET.OpenGL.GLEnum)(int)Silk.NET.OpenGL.PixelType.Float, pin);
                    }
                }
                gl.ReadBuffer(Silk.NET.OpenGL.ReadBufferMode.None);
            }
            fbo.UnBind();

            foreach (float objectIndex in objectIndices)
            {
                int index = (int)objectIndex - 1;

                if (index >= 0 && index < touchableObject.Count)
                {
                    return touchableObject[index];
                }
            }

            return null;
        }



        internal bool MoveCheck(Vector2 Point, out MouseCursor.Status Status, out MouseCursor NewCursor)
        {
            NewCursor = null;

            if (!Loading.SimulationSetup)
            {
                Status = MouseCursor.Status.Default;
                return false;
            }

            CarBase Car = TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar];

			if (renderer.Camera.CurrentMode != CameraViewMode.Interior && renderer.Camera.CurrentMode != CameraViewMode.InteriorLookAhead || !Car.CarSections.ContainsKey(CarSectionType.Interior))
            {
                Status = MouseCursor.Status.Default;
                return false;
            }

            Status = MouseCursor.Status.Default;

            
            int add = Car.CarSections[CarSectionType.Interior].CurrentAdditionalGroup + 1;

            if (add >= Car.CarSections[CarSectionType.Interior].Groups.Length)
            {
                return false;
            }

            TouchElement[] TouchElements = Car.CarSections[CarSectionType.Interior].Groups[add].TouchElements;

            if (TouchElements == null)
            {
                return false;
            }

            ObjectState pickedObject = ParseFBO(Point, 5, 5);

            foreach (TouchElement TouchElement in TouchElements.Where(x => x.Element.internalObject == pickedObject))
            {
                if (TouchElement.MouseCursor != null)
                {
                    Status = MouseCursor.Status.Default;
                    NewCursor = TouchElement.MouseCursor;
                    return true;
                }
                foreach (int index in TouchElement.ControlIndices)
                {
                    switch (Interface.CurrentControls[index].Command)
                    {
                        case Translations.Command.PowerIncrease:
                        case Translations.Command.BrakeIncrease:
                        case Translations.Command.ReverserForward:
                            Status = MouseCursor.Status.Plus;
                            break;
                        case Translations.Command.PowerDecrease:
                        case Translations.Command.BrakeDecrease:
                        case Translations.Command.ReverserBackward:
                            Status = MouseCursor.Status.Minus;
                            break;
                    }
                }
            }
            return pickedObject != null;
        }

        internal void TouchCheck(Vector2 Point)
        {
            if (!Loading.SimulationSetup)
            {
                return;
            }

            CarBase Car = TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar];

			if (renderer.Camera.CurrentMode != CameraViewMode.Interior && renderer.Camera.CurrentMode != CameraViewMode.InteriorLookAhead || !Car.CarSections.ContainsKey(CarSectionType.Interior))
            {
                return;
            }

            int add = Car.CarSections[CarSectionType.Interior].CurrentAdditionalGroup + 1;

            if (add >= Car.CarSections[CarSectionType.Interior].Groups.Length)
            {
                return;
            }

            TouchElement[] TouchElements = Car.CarSections[0].Groups[add].TouchElements;

            if (TouchElements == null)
            {
                return;
            }

            ObjectState pickedObject = ParseFBO(Point, 5, 5);

            foreach (TouchElement TouchElement in TouchElements.Where(x => x.Element.internalObject == pickedObject))
            {
                foreach (int index in TouchElement.ControlIndices)
                {
                    if (Interface.CurrentControls[index].DigitalState != DigitalControlState.Pressed && TrainManager.PlayerTrain.Plugin != null)
                    {
						TrainManager.PlayerTrain.Plugin.TouchEvent(add, Interface.CurrentControls[index].Command);
					}
                    Interface.CurrentControls[index].AnalogState = 1.0;
                    Interface.CurrentControls[index].DigitalState = DigitalControlState.Pressed;
                    MainLoop.AddControlRepeat(index);
                }
            }

            prePickedObject = pickedObject;
        }

        internal void LeaveCheck(Vector2 Point)
        {
            if (!Loading.SimulationSetup)
            {
                return;
            }

            CarBase Car = TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar];

			if (renderer.Camera.CurrentMode != CameraViewMode.Interior && renderer.Camera.CurrentMode != CameraViewMode.InteriorLookAhead || !Car.CarSections.ContainsKey(CarSectionType.Interior))
            {
                return;
            }

            int add = Car.CarSections[CarSectionType.Interior].CurrentAdditionalGroup + 1;
            if (add >= Car.CarSections[CarSectionType.Interior].Groups.Length)
            {
                return;
            }

            TouchElement[] TouchElements = Car.CarSections[CarSectionType.Interior].Groups[add].TouchElements;

            if (TouchElements == null)
            {
                return;
            }

            ObjectState pickedObject = ParseFBO(Point, 5, 5);

            foreach (TouchElement TouchElement in TouchElements)
            {
                if (TouchElement.Element.internalObject == pickedObject)
                {
                    Car.CarSections[CarSectionType.Interior].CurrentAdditionalGroup = TouchElement.JumpScreenIndex;
                    // Force a show / hide of the car sections to ensure that the touch stack is correctly updated
                    Car.ChangeCarSection(CarSectionType.Interior, false, true);

                    foreach (var index in TouchElement.SoundIndices)
                    {
                        if (Car.Sounds.Touch.ContainsKey(index))
                        {
                            Car.Sounds.Touch[index].Play(TrainManager.PlayerTrain.Cars[TrainManager.PlayerTrain.DriverCar], false);
                        }
                    }
                }

                // HACK: Normally terminate the command issued once.
                if (TouchElement.Element.internalObject == pickedObject || (pickedObject != prePickedObject && TouchElement.Element.internalObject == prePickedObject))
                {
                    foreach (int index in TouchElement.ControlIndices)
                    {
                        Interface.CurrentControls[index].AnalogState = 0.0;
                        Interface.CurrentControls[index].DigitalState = DigitalControlState.Released;
                        MainLoop.RemoveControlRepeat(index);
                    }
                }
            }
        }
    }
}

