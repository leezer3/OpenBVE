using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;

using LibRender2.Backgrounds;
using LibRender2.Cameras;
using LibRender2.Fogs;
using LibRender2.Lightings;
using LibRender2.Loadings;
using LibRender2.MotionBlurs;
using LibRender2.Objects;
using LibRender2.Overlays;
using LibRender2.Primitives;
using LibRender2.Screens;
using LibRender2.Shaders;
using LibRender2.ShadowMapping;
using LibRender2.SilkNet;
using LibRender2.Text;
using LibRender2.Textures;
using LibRender2.Upscaling;
using LibRender2.Viewports;

using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.FileSystem;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Objects;
using OpenBveApi.Routes;
using OpenBveApi.Textures;
using OpenBveApi.World;

using Silk.NET.OpenGL;
using GLPixelFormat = Silk.NET.OpenGL.PixelFormat;
using Path = OpenBveApi.Path;
using PixelFormat = OpenBveApi.Textures.PixelFormat;
using Shader = LibRender2.Shaders.Shader;
using Texture = OpenBveApi.Textures.Texture;
using Vector2 = OpenBveApi.Math.Vector2;
using Vector3 = OpenBveApi.Math.Vector3;

namespace LibRender2

{

	public abstract class BaseRenderer

	{

		// constants

		protected const float inv255 = 1.0f / 255.0f;

		/// <summary>Holds the lock for GDI Plus functions</summary>

		public static readonly object GdiPlusLock = new object();

		/// <summary>The callback to the host application</summary>

		internal HostInterface currentHost;

		/// <summary>The host filesystem</summary>

		internal FileSystem fileSystem;

		/// <summary>Holds a reference to the current options</summary>

		internal BaseOptions currentOptions;


		public List<ObjectState> StaticObjectStates;
		public List<ObjectState> DynamicObjectStates;
		public VisibleObjectLibrary VisibleObjects;



		protected int[] ObjectsSortedByStart;
		protected int[] ObjectsSortedByEnd;
		protected int ObjectsSortedByStartPointer;
		protected int ObjectsSortedByEndPointer;
		protected internal double LastUpdatedTrackPosition;

		/// <summary>Whether ReShade is in use</summary>

		/// <remarks>Don't use OpenGL error checking with ReShade, as this breaks</remarks>

		public bool ReShadeInUse;

		/// <summary>A dummy VAO used when working with procedural data within the shader</summary>

		public VertexArrayObject dummyVao;

		public Screen Screen;

		/// <summary>The track follower for the main camera</summary>

		public TrackFollower CameraTrackFollower;
		public bool RenderThreadJobWaiting;


		/// <summary>Holds a reference to the current interface type of the game (Used by the renderer)</summary>

		public InterfaceType CurrentInterface
		{
			get => currentInterface;

			set

			{
				previousInterface = currentInterface;
				currentInterface = value;
			}
		}



		/// <summary>Gets the scale factor for the current display</summary>

		public Vector2 ScaleFactor
		{
			get
			{
				if (currentHost.Application == HostApplication.TrainEditor || currentHost.Application == HostApplication.TrainEditor2)
				{
					// accessing display device under SDL2 GLControl fails, scale not supported here anyways
					return Vector2.One;
				}

				if (_scaleFactor.X > 0)
				{
					return _scaleFactor;
				}

				// guard against the fact that some systems return a scale factor of zero

				double scale = SilkNet.DisplayMode.GetScaleFactor(SilkWindow);

				_scaleFactor = new Vector2(Math.Max(scale, 1), Math.Max(scale, 1));

				return _scaleFactor;

			}

		}

		private static Vector2 _scaleFactor = new Vector2(-1, -1);


		/// <summary>Holds a reference to the previous interface type of the game</summary>

		public InterfaceType PreviousInterface => previousInterface;



		//Backing properties for the interface values

		private InterfaceType currentInterface = InterfaceType.Normal;

		private InterfaceType previousInterface = InterfaceType.Normal;

		public CameraProperties Camera;

		public Lighting Lighting;

		public Background Background;

		public Fog Fog;

		public Marker Marker;

		public OpenGlString OpenGlString;

		public TextureManager TextureManager;

		public Cube Cube;

		public Rectangle Rectangle;

		public Particle Particle;

		public Loading Loading;

		public Keys Keys;

		public MotionBlur MotionBlur;

		public Fonts Fonts;



		public Matrix4D CurrentProjectionMatrix;

		public Matrix4D CurrentViewMatrix;



		public Vector3 TransformedLightPosition;



		protected List<Matrix4D> projectionMatrixList;

		protected List<Matrix4D> viewMatrixList;



		public List<int> usedTrackColors = new List<int>();

		public Dictionary<int, RailPath> trackColors = new Dictionary<int, RailPath>();

#if RELEASE

#pragma warning disable 0219, CS0169

#endif

		/// <summary>Holds the last openGL error</summary>

		/// <remarks>Is only used in debug builds, hence the pragma</remarks>

		private GLEnum lastError;

		/// <summary>The last openGL error which was reported to the user / log</summary>

		private GLEnum lastReportedError = GLEnum.NoError;

#if RELEASE

#pragma warning restore 0219, CS0169

#endif



		/// <summary>The current shader in use</summary>

		public AbstractShader CurrentShader;



		public Shader DefaultShader;



		/// <summary>Shader used by the rail path overlay, created on first use.</summary>

		public LineShader LineShader;

		/// <summary>Set if the rail path shader could not be created, to avoid retrying every frame.</summary>

		private bool lineShaderFailed;



		/// <summary>Manages the Cascaded Shadow Mapping (CSM) system.</summary>

		public Shadows Shadows;



		/// <summary>Whether shadows are enabled.</summary>

		public bool ShadowsEnabled => Shadows?.Enabled ?? false;



		/// <summary>Shadow strength: 0=invisible, 1=full darkness.</summary>

		public float ShadowStrength => Shadows?.Strength ?? 0.7f;



		/// <summary>Whether lighting is enabled in the debug options</summary>

		public bool OptionLighting = true;



		/// <summary>Whether normals rendering is enabled in the debug options</summary>

		private bool optionNormals = false;



		/// <summary>Whether normals rendering is enabled in the debug options</summary>

		/// <remarks>Disposing the normals VAO when disabled frees the duplicate vertex buffer held in RAM.</remarks>

		public bool OptionNormals

		{

			get => optionNormals;

			set

			{

				if (value == optionNormals)

				{

					return;

				}



				optionNormals = value;

				if (!value)

				{

					DisposeNormalsVAOs();

					// Force the GC so the freed normals buffers are gone from RAM immediately.

					GC.Collect();

					GC.WaitForPendingFinalizers();

				}

			}

		}



		private void DisposeNormalsVAOs()

		{

			if (StaticObjectStates != null)

			{

				foreach (var state in StaticObjectStates)

				{

					DisposeNormalsVAO(state);

				}

			}



			if (DynamicObjectStates != null)

			{

				foreach (var state in DynamicObjectStates)

				{

					DisposeNormalsVAO(state);

				}

			}

		}



		private static void DisposeNormalsVAO(ObjectState state)

		{

			if (state?.Prototype?.Mesh?.NormalsVAO is VertexArrayObject normalsVao)

			{

				normalsVao.UnBind();

				normalsVao.Dispose();

				state.Prototype.Mesh.NormalsVAO = null;

			}

		}



		/// <summary>Whether back face culling is enabled</summary>

		public bool OptionBackFaceCulling = true;



		/// <summary>Whether WireFrame rendering is enabled in the debug options</summary>

		public bool OptionWireFrame = false;



		/// <summary>The current viewport mode</summary>

		protected ViewportMode CurrentViewportMode = ViewportMode.Scenery;



		/// <summary>The current debug output mode</summary>

		public OutputMode CurrentOutputMode = OutputMode.Default;



		/// <summary>The previous debug output mode</summary>

		public OutputMode PreviousOutputMode = OutputMode.Default;



		/// <summary>The currently displayed timetable</summary>

		public DisplayedTimetable CurrentTimetable = DisplayedTimetable.None;



		/// <summary>The total number of OpenGL triangles in the current frame</summary>

		public int InfoTotalTriangles;



		/// <summary>The total number of OpenGL triangle strips in the current frame</summary>

		public int InfoTotalTriangleStrip;



		/// <summary>The total number of OpenGL quad strips in the current frame</summary>

		public int InfoTotalQuadStrip;



		/// <summary>The total number of OpenGL quads in the current frame</summary>

		public int InfoTotalQuads;



		/// <summary>The total number of OpenGL polygons in the current frame</summary>

		public int InfoTotalPolygon;



		/// <summary>The game's current framerate</summary>

		public double FrameRate = 1.0;



		/// <summary>Whether Blend is enabled in openGL</summary>

		private bool blendEnabled;



		private BlendingFactor blendSrcFactor;



		private BlendingFactor blendDestFactor;



		/// <summary>Whether Alpha Testing is enabled in openGL</summary>

		private bool alphaTestEnabled;



		/// <summary>The current AlphaFunc comparison</summary>

		private AlphaFunction alphaFuncComparison;



		/// <summary>The current AlphaFunc comparison value</summary>

		private float alphaFuncValue;



		/// <summary>Whether SampleAlphaToCoverage is currently enabled between Begin/EndAlphaToCoverage</summary>

		private bool alphaToCoverageActive;



		/// <summary>Stores the alpha test state saved by BeginAlphaToCoverage</summary>

		private bool alphaToCoveragePreviousAlphaTestEnabled;

		private AlphaFunction alphaToCoveragePreviousCompare;

		private float alphaToCoveragePreviousValue;



		/// <summary>Stores the most recently bound texture</summary>

		public OpenGlTexture LastBoundTexture;



		internal Color32 lastColor;



		/// <summary>Holds the handle of the last VAO bound by openGL</summary>

		public int lastVAO;



		protected internal Texture _programLogo;



		protected internal Texture whitePixel;

		/// <summary>A dummy 1x1 depth texture with comparison enabled, used when shadows are disabled to satisfy driver requirements.</summary>

		internal int nullDepthMap; 



		private bool logoError;



		/// <summary>Gets the current program logo</summary>

		public Texture ProgramLogo

		{

			get

			{

				if (_programLogo != null || logoError)

				{

					return _programLogo;

				}

				try

				{

					if (Screen.Width > 1024)

					{

						currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("In-game"), "logo_1024.png"), TextureParameters.NoChange, out _programLogo, true);

					}

					else if (Screen.Width > 512)

					{

						currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("In-game"), "logo_512.png"), TextureParameters.NoChange, out _programLogo, true);

					}

					else

					{

						currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("In-game"), "logo_256.png"), TextureParameters.NoChange, out _programLogo, true);

					}

				}

				catch

				{

					_programLogo = null;

					logoError = true;

				}

				return _programLogo;

			}

		}



		/// <summary>A joystick icon</summary>

		public Texture JoystickTexture;

		/// <summary>A keyboard icon</summary>

		public Texture KeyboardTexture;

		/// <summary>A generic gamepad icon</summary>

		public Texture GamepadTexture;

		/// <summary>An XInput gamepad icon</summary>

		public Texture XInputTexture;

		/// <summary>A Mascon 2-Handle controller icon</summary>

		public Texture MasconTexture;

		/// <summary>A raildriver icon</summary>

		public Texture RailDriverTexture;
		/// <summary>The spatial upscaler (FSR 1.0 / SGSR v1), dormant when set to Off</summary>
		public Upscaler Upscaler;
		/// <summary>Offscreen MSAA target used when no spatial upscaler is active</summary>
		public NativeMsaa NativeMsaa;

		/// <summary>The Silk.NET window, set by Silk hosts.</summary>
		public Silk.NET.Windowing.IWindow SilkWindow;

		/// <summary>Whether the GL context is current on this thread (for VAO creation routing).</summary>
		public bool IsGLContextCurrent
		{

			get { return SilkWindow != null && SilkWindow.GLContext.IsCurrent; }

		}

		public bool LoadLogo()

		{

			return currentHost.LoadTexture(ref _programLogo, OpenGlTextureWrapMode.ClampClamp);

		}



		/*

		 * List of VBO and IBO to delete on the next frame pass

		 * This needs to be done here as opposed to in the finalizer

		 */

		internal static readonly List<int> vaoToDelete = new List<int>();

		internal static readonly List<int> vboToDelete = new List<int>();

		internal static readonly List<int> iboToDelete = new List<int>();



		public Dictionary<Texture, HashSet<Vector3>> CubesToDraw = new Dictionary<Texture, HashSet<Vector3>>();

		

		protected BaseRenderer(HostInterface CurrentHost, BaseOptions CurrentOptions, FileSystem FileSystem)

		{

			currentHost = CurrentHost;

			currentOptions = CurrentOptions;

			fileSystem = FileSystem;

			OptionAlphaInstancing = currentOptions.InstancedAlpha;

			Screen = new Screen(this);

			Camera = new CameraProperties(this);

			Lighting = new Lighting(this);

			Marker = new Marker(this);

			Shadows = new Shadows(this);



			projectionMatrixList = new List<Matrix4D>();

			viewMatrixList = new List<Matrix4D>();

			Fonts = new Fonts(currentHost, this, CurrentOptions.Font);

			VisibilityThread = new Thread(RunVisibiliityThread);

			VisibilityThread.Start();

			RenderThreadJobs = new ConcurrentQueue<ThreadStart>();

		}





		/// <summary>Call this once to initialise the renderer</summary>

		/// <remarks>A call to DeInitialize should be made when closing the program to release resources</remarks>

		[HandleProcessCorruptedStateExceptions] //As some graphics cards crash really nastily if we request unsupported features

		public virtual void Initialize()

		{

			catch

			{

				// Vulkan is optional; missing loader/driver must never stop the GL renderer.

			}

			try

			{

				if (DefaultShader == null)

				{

					DefaultShader = new Shader(this, "default", "default", true);

				}

				DefaultShader.Activate();

				DefaultShader.SetMaterialAmbient(Color32.White);

				DefaultShader.SetMaterialDiffuse(Color32.White);

				DefaultShader.SetMaterialSpecular(Color32.White);

				lastColor = Color32.White;

				DefaultShader.Deactivate();

				dummyVao = new VertexArrayObject();

			}

			catch

			{

				currentHost.AddMessage(MessageType.Error, false, "Initializing the default shaders failed.");

				SilkGl.Context.GetError();

				try

				{

					/*

					 * Nasty little edge case with some Intel graphics- They create the shader OK

					 * but it crashes on use, but remains active

					 * Deactivate it, otherwise we get a grey screen

					 */

					DefaultShader?.Deactivate();

				}

				catch

				{

					// ignored

					SilkGl.Context.GetError();

				}



			}



			if (DefaultShader == null)

			{

				// Shader failed to load, but no exception

				currentHost.AddMessage(MessageType.Error, false, "Initializing the default shaders failed.");

			}



            Background = new Background(this);

			Fog = new Fog(this);

			OpenGlString = new OpenGlString(this); //text shader shares the rectangle fragment shader

			TextureManager = new TextureManager(currentHost, this);

			Cube = new Cube(this);

			Rectangle = new Rectangle(this);

			Particle = new Particle(this);

			Loading = new Loading(this);

			Keys = new Keys(this);

			MotionBlur = new MotionBlur(this);
			Upscaler = new Upscaler(this);
			NativeMsaa = new NativeMsaa(this);



			StaticObjectStates = new List<ObjectState>();

			DynamicObjectStates = new List<ObjectState>();

			VisibleObjects = new VisibleObjectLibrary(this);

			whitePixel = new Texture(new Texture(1, 1, PixelFormat.RGBAlpha, new byte[] {255, 255, 255, 255}, (Color24[])null));

			nullDepthMap = (int)SilkGl.Context.GenTexture();

			SilkGl.Context.BindTexture(TextureTarget.Texture2D, nullDepthMap);

			SilkGl.Context.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.DepthComponent16, 1, 1, 0, GLPixelFormat.DepthComponent, PixelType.UnsignedShort, IntPtr.Zero);

			SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.CompareRefToTexture);

			SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);

			SilkGl.Context.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);

			SilkGl.Context.BindTexture(TextureTarget.Texture2D, 0);

			SilkGl.Context.ClearColor(currentOptions.ClearColor.R * inv255, currentOptions.ClearColor.G * inv255, currentOptions.ClearColor.B * inv255, 1.0f);

			SilkGl.Context.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

			SilkGl.Context.Enable(EnableCap.DepthTest);

			SilkGl.Context.DepthFunc(DepthFunction.Lequal);

			SetBlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

			SilkGl.Context.Enable(EnableCap.CullFace);

			SilkGl.Context.CullFace(TriangleFace.Front);

			SilkGl.Context.Disable(EnableCap.Dither);



			if (currentHost.Platform == HostPlatform.MicrosoftWindows || currentHost.Platform == HostPlatform.WINE)

			{

				// n.b. ReShade only relevant on Windows / WINE

				// ReSharper disable once PossibleNullReferenceException

				string openGLdll = Path.CombineFile(Path.GetDirectoryName(Assembly.GetEntryAssembly().Location), "opengl32.dll");



				if (File.Exists(openGLdll))

				{

					FileVersionInfo glVersionInfo = FileVersionInfo.GetVersionInfo(openGLdll);

					if (glVersionInfo.ProductName == @"ReShade")

					{

						ReShadeInUse = true;

					}

				}

			}



			// icons for use in GL menus

			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "keyboard.png"), TextureParameters.NoChange, out KeyboardTexture);

			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "gamepad.png"), TextureParameters.NoChange, out GamepadTexture);

			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "xbox.png"), TextureParameters.NoChange, out XInputTexture);

			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "zuki.png"), TextureParameters.NoChange, out MasconTexture);

			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "joystick.png"), TextureParameters.NoChange, out JoystickTexture);

			currentHost.RegisterTexture(Path.CombineFile(fileSystem.GetDataFolder("Menu"), "raildriver.png"), TextureParameters.NoChange, out RailDriverTexture);



			Lighting.Initialize();

			Shadows.Initialize();

        }



		/// <summary>

		/// Call this when the user changes shadow settings at runtime

		/// (e.g. from an in-game options menu). This will recreate

		/// GPU resources to match the new settings.

		/// </summary>

		public void ReloadShadowSettings()

		{

			fileSystem.AppendToLogFile("[CSM] Reloading shadow settings from options...");

			Shadows.Initialize();

		}



		/// <summary>Deinitializes the renderer</summary>

		public void DeInitialize()

		{

			// Flush caches while the GL context is alive.

			try

			{

				TextureManager?.UnloadAllTextures(false);

			}

			catch

			{

				// Ignored - best effort cleanup during shutdown

			}

			try

			{

				currentHost?.ClearObjectCaches();

				currentHost?.ClearErrors();

			}

			catch

			{

				// Ignored - best effort cleanup during shutdown

			}

			if (nullDepthMap != 0)

			{

				SilkGl.Context.DeleteTexture(nullDepthMap);

				nullDepthMap = 0;

			}

			if (identityMatrixBuffer != 0)

			{

				SilkGl.Context.DeleteBuffer(identityMatrixBuffer);

				identityMatrixBuffer = 0;

			}
			Upscaler?.Dispose();
			NativeMsaa?.Dispose();
			// terminate spinning thread

			VisibilityThreadShouldRun = false;

		}

		

		/// <summary>Performs the CSM shadow depth rendering pass for all geometry.</summary>

		protected void PerformCSMShadowPass() => Shadows.RenderPass();



		/// <summary>Binds cascading shadow data to the default shader.</summary>

		protected void BindCSMToDefaultShader() => Shadows.Bind(DefaultShader);



		internal PrimitiveType GetPrimitiveType(FaceFlags flags)

		{

			switch (flags & FaceFlags.FaceTypeMask)

			{

				case FaceFlags.Triangles: return PrimitiveType.Triangles;

				case FaceFlags.TriangleStrip: return PrimitiveType.Triangles;

				case FaceFlags.Quads: return PrimitiveType.Triangles;

				case FaceFlags.QuadStrip: return PrimitiveType.Triangles;

				default: return PrimitiveType.Triangles;

			}

		}



		/// <summary>Performs cleanup of disposed resources</summary>

		public void ReleaseResources()

		{

			//Must remember to lock on the lists as the destructor is in a different thread

			lock (vaoToDelete)

			{

				foreach (int VAO in vaoToDelete)

				{

					SilkGl.Context.DeleteVertexArray(VAO);

				}

				vaoToDelete.Clear();

			}



			lock (vboToDelete)

			{

				foreach (int VBO in vboToDelete)

				{

					SilkGl.Context.DeleteBuffer(VBO);

				}

				vboToDelete.Clear();

			}



			lock (iboToDelete)

			{

				foreach (int IBO in iboToDelete)

				{

					SilkGl.Context.DeleteBuffer(IBO);

				}

				iboToDelete.Clear();

			}

		}



		/// <summary>

		/// Performs a reset of OpenGL to the default state

		/// </summary>

		public virtual void ResetOpenGlState()

		{

			SilkGl.Context.Enable(EnableCap.CullFace);

			SilkGl.Context.CullFace(TriangleFace.Front);

			SetBlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

			UnsetBlendFunc();

			SilkGl.Context.Enable(EnableCap.DepthTest);

			SilkGl.Context.DepthFunc(DepthFunction.Lequal);

			SilkGl.Context.Disable(EnableCap.DepthClamp);

			SilkGl.Context.DepthMask(true);

			SetAlphaFunc(AlphaFunction.Greater, 0.9f);

		}



		public void PushMatrix(MatrixMode Mode)

		{

			switch (Mode)

			{

				case MatrixMode.Modelview:

					viewMatrixList.Add(CurrentViewMatrix);

					break;

				case MatrixMode.Projection:

					projectionMatrixList.Add(CurrentProjectionMatrix);

					break;

				default:

					throw new ArgumentOutOfRangeException(nameof(Mode), Mode, null);

			}

		}



		public void PopMatrix(MatrixMode Mode)

		{

			switch (Mode)

			{

				case MatrixMode.Modelview:

					CurrentViewMatrix = viewMatrixList.Last();

					viewMatrixList.RemoveAt(viewMatrixList.Count - 1);

					break;

				case MatrixMode.Projection:

					CurrentProjectionMatrix = projectionMatrixList.Last();

					projectionMatrixList.RemoveAt(projectionMatrixList.Count - 1);

					break;

				default:

					throw new ArgumentOutOfRangeException(nameof(Mode), Mode, null);

			}

		}



		public void Reset()

		{

			currentHost.ClearAnimatedObjectCache();

			currentHost.PruneStaleStaticObjects();

			TextureManager.UnloadAllTextures(true);

			VisibleObjects.Clear();

		}



		public int CreateStaticObject(StaticObject Prototype, Vector3 Position, Transformation WorldTransformation, Transformation LocalTransformation, ObjectDisposalMode AccurateObjectDisposal, ObjectCreationParameters Parameters, double BlockLength)

		{

			Matrix4D Rotate = (Matrix4D)new Transformation(LocalTransformation ?? Transformation.NullTransformation, WorldTransformation);

			return CreateStaticObject(Position, Prototype, LocalTransformation, Rotate, AccurateObjectDisposal, Parameters, BlockLength);

		}



		public int CreateStaticObject(Vector3 Position, StaticObject Prototype, Transformation LocalTransformation, Matrix4D Rotate, ObjectDisposalMode AccurateObjectDisposal, ObjectCreationParameters Parameters, double BlockLength)

		{

			if (Prototype == null)

			{

				return -1;

			}



			Matrix4D Translate = Matrix4D.CreateTranslation(Position.X, Position.Y, -Position.Z);



			if (Prototype.Mesh.Faces.Length == 0)

			{

				//Null object- Waste of time trying to calculate anything for these

				return -1;

			}



			float startingDistance = float.MaxValue;

			float endingDistance = float.MinValue;



			if (AccurateObjectDisposal == ObjectDisposalMode.Accurate)

			{

				foreach (VertexTemplate vertex in Prototype.Mesh.Vertices)

				{

					Vector3 Coordinates = new Vector3(vertex.Coordinates);

					Coordinates.Rotate(LocalTransformation ?? Transformation.NullTransformation);



					if (Coordinates.Z < startingDistance)

					{

						startingDistance = (float)Coordinates.Z;

					}



					if (Coordinates.Z > endingDistance)

					{

						endingDistance = (float)Coordinates.Z;

					}

				}



				startingDistance += (float)Parameters.AccurateObjectDisposalZOffset;

				endingDistance += (float)Parameters.AccurateObjectDisposalZOffset;

			}



			const double minBlockLength = 20.0;



			if (BlockLength < minBlockLength)

			{

				BlockLength *= Math.Ceiling(minBlockLength / BlockLength);

			}



			switch (AccurateObjectDisposal)

			{

				case ObjectDisposalMode.Accurate:

					startingDistance += (float)Parameters.TrackPosition;

					endingDistance += (float)Parameters.TrackPosition;

					double z = BlockLength * Math.Floor(Parameters.TrackPosition / BlockLength);

					Parameters.StartingDistance = Math.Min(z - BlockLength, startingDistance);

					Parameters.EndingDistance = Math.Max(z + 2.0 * BlockLength, endingDistance);

					startingDistance = (float)(BlockLength * Math.Floor(Parameters.StartingDistance / BlockLength));

					endingDistance = (float)(BlockLength * Math.Ceiling(Parameters.EndingDistance / BlockLength));

					break;

				case ObjectDisposalMode.Legacy:

					startingDistance = (float)Parameters.StartingDistance;

					endingDistance = (float)Parameters.EndingDistance;

					break;

				case ObjectDisposalMode.Mechanik:

					startingDistance = (float)Parameters.StartingDistance;

					endingDistance = (float)Parameters.EndingDistance + 1500;

					if (startingDistance < 0)

					{

						startingDistance = 0;

					}

					break;

			}

			StaticObjectStates.Add(new ObjectState

			{

				Prototype = Prototype,

				Translation = Translate,

				Rotate = Rotate,

				StartingDistance = startingDistance,

				EndingDistance = endingDistance,

				WorldPosition = Position,

				DisableShadowCasting = Parameters.DisableShadowCasting

			});

			

			foreach (MeshFace face in Prototype.Mesh.Faces)

			{

				switch (face.Flags & FaceFlags.FaceTypeMask)

				{

					case FaceFlags.Triangles:

						InfoTotalTriangles++;

						break;

					case FaceFlags.TriangleStrip:

						InfoTotalTriangleStrip++;

						break;

					case FaceFlags.Quads:

						InfoTotalQuads++;

						break;

					case FaceFlags.QuadStrip:

						InfoTotalQuadStrip++;

						break;

					case FaceFlags.Polygon:

						InfoTotalPolygon++;

						break;

				}

			}



			return StaticObjectStates.Count - 1;

		}



		public void CreateDynamicObject(ref ObjectState internalObject)

		{

			if (internalObject == null)

			{

				internalObject = new ObjectState( new StaticObject(currentHost));

			}



			internalObject.Prototype.Dynamic = true;



			DynamicObjectStates.Add(internalObject);

		}



		/// <summary>Initializes the visibility of all objects within the game world</summary>

		/// <remarks>If the new renderer is enabled, this must be run in a thread processing an openGL context in order to successfully create

		/// the required VAO objects</remarks>

		public void InitializeVisibility()

		{

			for (int i = 0; i < StaticObjectStates.Count; i++)

			{

				VAOExtensions.CreateOrUpdateVAO(StaticObjectStates[i].Prototype.Mesh, false, DefaultShader.VertexLayout, this);

				/*

				 * n.b.

				 * Only create the actual matrix buffer at first frame render time

				 * I can't find why at the minute, but Object Viewer otherwise doesn't show them, and attempting

				 * to retrieve previously set matricies from the shader shows all zeros

				 *

				 * Probably a timing issue, but it works doing it that way :/

				 */

			}

			for (int i = 0; i < DynamicObjectStates.Count; i++)

			{

				VAOExtensions.CreateOrUpdateVAO(DynamicObjectStates[i].Prototype.Mesh, false, DefaultShader.VertexLayout, this);

			}

            ObjectsSortedByStart = StaticObjectStates.Select((x, i) => new { Index = i, Distance = x.StartingDistance }).OrderBy(x => x.Distance).Select(x => x.Index).ToArray();

			ObjectsSortedByEnd = StaticObjectStates.Select((x, i) => new { Index = i, Distance = x.EndingDistance }).OrderBy(x => x.Distance).Select(x => x.Index).ToArray();

			ObjectsSortedByStartPointer = 0;

			ObjectsSortedByEndPointer = 0;

			

			if (currentOptions.ObjectDisposalMode == ObjectDisposalMode.QuadTree)

			{

				foreach (ObjectState state in StaticObjectStates)

				{

					VisibleObjects.quadTree.Add(state, Orientation3.Default);

				}

				VisibleObjects.quadTree.Initialize(currentOptions.QuadTreeLeafSize);

				UpdateQuadTreeVisibility();

			}

			else

			{

				double p = CameraTrackFollower.TrackPosition + Camera.Alignment.Position.Z;

				foreach (ObjectState state in StaticObjectStates.Where(recipe => recipe.StartingDistance <= p + Camera.ForwardViewingDistance && recipe.EndingDistance >= p - Camera.BackwardViewingDistance))

				{

					VisibleObjects.ShowObject(state, ObjectType.Static);

				}

			}

		}



		private VisibilityUpdate updateVisibility;

		/// <summary>The lock to be held whilst visibility updates or loading operations are in progress</summary>

		public object VisibilityUpdateLock = new object();

		

		public bool VisibilityThreadShouldRun = true;



		public Thread VisibilityThread;



		private void RunVisibiliityThread()

		{

			while (VisibilityThreadShouldRun)

			{

				lock (VisibilityUpdateLock)

				{

					if (updateVisibility != VisibilityUpdate.None && CameraTrackFollower != null)

					{

						UpdateVisibility(CameraTrackFollower.TrackPosition + Camera.Alignment.Position.Z);

					}

				}



				if (updateVisibility == VisibilityUpdate.None)

				{

					Thread.Sleep(100);

				}

			}

		}



		public void UpdateVisibility(bool force)

		{

			updateVisibility = force ? VisibilityUpdate.Force : VisibilityUpdate.Normal;

		}



		private void UpdateVisibility(double trackPosition)

		{

			if (currentOptions.ObjectDisposalMode == ObjectDisposalMode.QuadTree)

			{

				UpdateQuadTreeVisibility();

			}

			else

			{

				if (updateVisibility == VisibilityUpdate.Normal)

				{

					UpdateLegacyVisibility(trackPosition);

				}

				else

				{

					/*

					 * The original visibility algorithm fails to handle correctly cases where the

					 * camera angle is rotated, but the track position does not change

					 *

					 * Horrible kludge...

					 */

					UpdateLegacyVisibility(trackPosition + 0.01);

					UpdateLegacyVisibility(trackPosition - 0.01);

				}

				

			}



			updateVisibility = VisibilityUpdate.None;

		}



		private void UpdateQuadTreeVisibility()

		{

			if (VisibleObjects == null || VisibleObjects.quadTree == null)

			{

				Thread.Sleep(10);

				return;

			}

			Camera.UpdateQuadTreeLeaf();

		}



		private void UpdateLegacyVisibility(double trackPosition)

		{

			if (ObjectsSortedByStart == null || ObjectsSortedByStart.Length == 0 || StaticObjectStates.Count == 0)

			{

				return;

			}

			double d = trackPosition - LastUpdatedTrackPosition;

			int n = ObjectsSortedByStart.Length;

			double p = CameraTrackFollower.TrackPosition + Camera.Alignment.Position.Z;



			if (d < 0.0)

			{

				if (ObjectsSortedByStartPointer >= n)

				{

					ObjectsSortedByStartPointer = n - 1;

				}



				if (ObjectsSortedByEndPointer >= n)

				{

					ObjectsSortedByEndPointer = n - 1;

				}



				// dispose

				while (ObjectsSortedByStartPointer >= 0)

				{

					int o = ObjectsSortedByStart[ObjectsSortedByStartPointer];



					if (StaticObjectStates[o].StartingDistance > p + Camera.ForwardViewingDistance)

					{

						VisibleObjects.HideObject(StaticObjectStates[o]);

						ObjectsSortedByStartPointer--;

					}

					else

					{

						break;

					}

				}



				// introduce

				while (ObjectsSortedByEndPointer >= 0)

				{

					int o = ObjectsSortedByEnd[ObjectsSortedByEndPointer];



					if (StaticObjectStates[o].EndingDistance >= p - Camera.BackwardViewingDistance)

					{

						if (StaticObjectStates[o].StartingDistance <= p + Camera.ForwardViewingDistance)

						{

							VisibleObjects.ShowObject(StaticObjectStates[o], ObjectType.Static);

						}



						ObjectsSortedByEndPointer--;

					}

					else

					{

						break;

					}

				}

			}

			else if (d > 0.0)

			{

				if (ObjectsSortedByStartPointer < 0)

				{

					ObjectsSortedByStartPointer = 0;

				}



				if (ObjectsSortedByEndPointer < 0)

				{

					ObjectsSortedByEndPointer = 0;

				}



				// dispose

				while (ObjectsSortedByEndPointer < n)

				{

					int o = ObjectsSortedByEnd[ObjectsSortedByEndPointer];



					if (StaticObjectStates[o].EndingDistance < p - Camera.BackwardViewingDistance)

					{

						VisibleObjects.HideObject(StaticObjectStates[o]);

						ObjectsSortedByEndPointer++;

					}

					else

					{

						break;

					}

				}

				n = ObjectsSortedByStart.Length;



				// introduce

				while (ObjectsSortedByStartPointer < n)

				{

					int o = ObjectsSortedByStart[ObjectsSortedByStartPointer];



					if (StaticObjectStates[o].StartingDistance <= p + Camera.ForwardViewingDistance)

					{

						if (StaticObjectStates[o].EndingDistance >= p - Camera.BackwardViewingDistance)

						{

							VisibleObjects.ShowObject(StaticObjectStates[o], ObjectType.Static);

						}



						ObjectsSortedByStartPointer++;

					}

					else

					{

						break;

					}

				}

			}



			LastUpdatedTrackPosition = trackPosition;

		}



		public void UpdateViewingDistances(double backgroundImageDistance)

		{

			double f = Math.Atan2(CameraTrackFollower.WorldDirection.Z, CameraTrackFollower.WorldDirection.X);

			double c = Math.Atan2(Camera.AbsoluteDirection.Z, Camera.AbsoluteDirection.X) - f;

			if (c < -Math.PI)

			{

				c += 2.0 * Math.PI;

			}

			else if (c > Math.PI)

			{

				c -= 2.0 * Math.PI;

			}



			double a0 = c - 0.5 * Camera.HorizontalViewingAngle;

			double a1 = c + 0.5 * Camera.HorizontalViewingAngle;

			double max;

			if (a0 <= 0.0 && a1 >= 0.0)

			{

				max = 1.0;

			}

			else

			{

				double c0 = Math.Cos(a0);

				double c1 = Math.Cos(a1);

				max = c0 > c1 ? c0 : c1;

				if (max < 0.0) max = 0.0;

			}



			double min;

			if (a0 <= -Math.PI || a1 >= Math.PI)

			{

				min = -1.0;

			}

			else

			{

				double c0 = Math.Cos(a0);

				double c1 = Math.Cos(a1);

				min = c0 < c1 ? c0 : c1;

				if (min > 0.0) min = 0.0;

			}



			double d = backgroundImageDistance + Camera.ExtraViewingDistance;

			Camera.ForwardViewingDistance = d * max;

			Camera.BackwardViewingDistance = -d * min;

			updateVisibility = VisibilityUpdate.Force;

		}



		/// <summary>Determines the maximum Anisotropic filtering level the system supports</summary>

		public void DetermineMaxAFLevel()

		{

			if (currentHost.Platform == HostPlatform.AppleOSX)

			{

				// Calling SilkGl.Context.GetString in this manner seems to be crashing the OS-X driver

				// As we only support newer Intel Macs, 16x AF is safe

				currentOptions.AnisotropicFilteringMaximum = 16;

				return;

			}

			

			string[] Extensions;

			try

			{

				Extensions = SilkGl.Context.GetExtensions();

				GLEnum error = SilkGl.Context.GetError();

				if (error == GLEnum.InvalidEnum)

				{

					// Doing this on a forward compatible GL context fails with invalid enum

					currentOptions.AnisotropicFilteringMaximum = 16;

					return;

				}

			}

			catch

			{

				currentOptions.AnisotropicFilteringMaximum = 0;

				currentOptions.AnisotropicFilteringLevel = 0;

				return;

			}

			currentOptions.AnisotropicFilteringMaximum = 0;



			foreach (string extension in Extensions)

			{

				if (string.Compare(extension, "GL_EXT_texture_filter_anisotropic", StringComparison.OrdinalIgnoreCase) == 0)

				{

					float n = SilkGl.Context.GetFloat((GetPName)GLEnum.MaxTextureMaxAnisotropy);

					int MaxAF = (int)Math.Round(n);



					if (MaxAF != currentOptions.AnisotropicFilteringMaximum)

					{

						currentOptions.AnisotropicFilteringMaximum = (int)Math.Round(n);

					}

					break;

				}

			}



			if (currentOptions.AnisotropicFilteringMaximum <= 0)

			{

				currentOptions.AnisotropicFilteringMaximum = 0;

				currentOptions.AnisotropicFilteringLevel = 0;

			}

			else if (currentOptions.AnisotropicFilteringLevel == 0 && currentOptions.AnisotropicFilteringMaximum > 0)

			{

				currentOptions.AnisotropicFilteringLevel = currentOptions.AnisotropicFilteringMaximum;

			}

			else if (currentOptions.AnisotropicFilteringLevel > currentOptions.AnisotropicFilteringMaximum)

			{

				currentOptions.AnisotropicFilteringLevel = currentOptions.AnisotropicFilteringMaximum;

			}

		}

		

		/// <summary>Updates the openGL viewport</summary>

		/// <param name="mode">The viewport change mode</param>

		public void UpdateViewport(ViewportChangeMode mode)

		{

			switch (mode)

			{

				case ViewportChangeMode.ChangeToScenery:

					CurrentViewportMode = ViewportMode.Scenery;

					break;

				case ViewportChangeMode.ChangeToCab:

					CurrentViewportMode = ViewportMode.Cab;

					break;

			}



			UpdateViewport(Screen.Width, Screen.Height);

		}

		/// <summary>
		/// Applies the GL viewport for the current rendering phase:
		/// the low-resolution scene size while the upscaler's scene pass is
		/// active, or the native window size otherwise.
		/// </summary>
		public void UpdateGlViewport()
		{
			if (Upscaler != null && Upscaler.ScenePhaseActive)
			{
				SilkGl.Context.Viewport(0, 0, Upscaler.SceneWidth, Upscaler.SceneHeight);
			}
			else
			{
				SilkGl.Context.Viewport(0, 0, Screen.Width, Screen.Height);
			}
		}

		/// <summary>
		/// Re-binds the active scene framebuffer when a subsystem (e.g. the shadow
		/// pass) has reset the framebuffer binding. Uses the upscaler's low-resolution
		/// target when active, otherwise the offscreen native MSAA target.
		/// </summary>
		public void RebindSceneTarget()
		{
			if (Upscaler != null && Upscaler.ScenePhaseActive)
			{
				Upscaler.RebindTarget();
			}
			else
			{
				NativeMsaa?.RebindTarget();
			}
		}

		/// <summary>Binds the active scene target for the world pass</summary>
		public void BeginScenePass()
		{
			if (Upscaler.Active)
			{
				Upscaler.BeginScene();
			}
			else
			{
				NativeMsaa.BeginScene();
			}
		}

		/// <summary>Resolves the active scene target before HUD rendering</summary>
		public void EndScenePass()
		{
			if (Upscaler.Active)
			{
				Upscaler.EndScene();
			}
			else
			{
				NativeMsaa.EndScene();
			}
		}

		/// <summary>Whether the blend stage is currently enabled</summary>
		public bool IsBlendEnabled()
		{
			return blendEnabled;
		}

		/// <summary>The current blend source factor</summary>
		public BlendingFactor GetBlendSrcFactor()
		{
			return blendSrcFactor;
		}

		/// <summary>The current blend destination factor</summary>
		public BlendingFactor GetBlendDestFactor()
		{
			return blendDestFactor;
		}

		protected virtual void UpdateViewport(int Width, int Height)

		{

			Screen.Width = Width;

			Screen.Height = Height;
			UpdateGlViewport();

			Screen.AspectRatio = Screen.Width / (double)Screen.Height;

			Camera.HorizontalViewingAngle = 2.0 * Math.Atan(Math.Tan(0.5 * Camera.VerticalViewingAngle) * Screen.AspectRatio);

			double nearClip = Math.Max(0.01, currentOptions.NearClipBase);

			CurrentProjectionMatrix = Matrix4D.CreatePerspectiveFieldOfView(Camera.VerticalViewingAngle, Screen.AspectRatio, nearClip, currentOptions.ViewingDistance);

		}



		public void ResetShader(Shader shader)

		{

#if DEBUG

			if (!ReShadeInUse)

			{

				lastError = SilkGl.Context.GetError();



				if (lastError != GLEnum.NoError && lastError != lastReportedError)

				{

					// Report the error once per distinct code instead of throwing:

					// throwing here killed the process with nothing at all written to

					// disk, which made GL state bugs impossible to diagnose from a

					// user report (see RouteViewer event markers hanging / vanishing)

					lastReportedError = lastError;

					const string message = "OpenGL error detected whilst resetting shader state: ";

					try

					{

						fileSystem?.AppendToLogFile(message + lastError);

					}

					catch

					{

						// ignored- logging must never be able to throw

					}

					currentHost.AddMessage(MessageType.Warning, false, message + lastError);

				}

			}

#endif



			shader.SetCurrentProjectionMatrix(Matrix4D.Identity);

			shader.SetCurrentModelViewMatrix(Matrix4D.Identity);

			shader.SetCurrentTextureMatrix(Matrix4D.Identity);

			shader.SetIsLight(false);

			shader.SetLightPosition(Vector3.Zero);

			shader.SetLightAmbient(Color24.White);

			shader.SetLightDiffuse(Color24.White);

			shader.SetLightSpecular(Color24.White);

			shader.SetLightModel(Lighting.LightModel);

			shader.SetMaterialAmbient(Color24.White);

			shader.SetMaterialDiffuse(Color24.White);

			shader.SetMaterialSpecular(Color24.White);

			shader.SetMaterialEmission(Color24.White);

			lastColor = Color32.White;

			shader.SetMaterialShininess(1.0f);

			shader.SetFog(false);

			shader.DisableTexturing();

			shader.SetTexture(0);

			shader.SetBrightness(1.0f);

			shader.SetOpacity(1.0f);

			shader.SetObjectIndex(0);

			shader.SetAlphaTest(false);

		}



		public void SetBlendFunc()

		{

			SetBlendFunc(blendSrcFactor, blendDestFactor);

		}



		public void SetBlendFunc(BlendingFactor srcFactor, BlendingFactor destFactor)

		{

			blendEnabled = true;

			blendSrcFactor = srcFactor;

			blendDestFactor = destFactor;

			SilkGl.Context.Enable(EnableCap.Blend);

			SilkGl.Context.BlendFunc(srcFactor, destFactor);

		}



		public void UnsetBlendFunc()

		{

			blendEnabled = false;

			SilkGl.Context.Disable(EnableCap.Blend);

		}



		public void RestoreBlendFunc()

		{

			if (blendEnabled)

			{

				SilkGl.Context.Enable(EnableCap.Blend);

				SilkGl.Context.BlendFunc(blendSrcFactor, blendDestFactor);

			}

			else

			{

				SilkGl.Context.Disable(EnableCap.Blend);

			}

		}



		/// <summary>Specifies the OpenGL alpha function to perform</summary>

		public void SetAlphaFunc()

		{

			SetAlphaFunc(alphaFuncComparison, alphaFuncValue);

		}



		/// <summary>Specifies the OpenGL alpha function to perform</summary>

		/// <param name="comparison">The comparison to use</param>

		/// <param name="value">The value to compare</param>

		public void SetAlphaFunc(AlphaFunction comparison, float value)

		{

			alphaTestEnabled = true;

			alphaFuncComparison = comparison;

			alphaFuncValue = value;

			CurrentShader.SetAlphaTest(true);

			CurrentShader.SetAlphaFunction(comparison, value);

        }



		/// <summary>Disables OpenGL alpha testing</summary>

		public void UnsetAlphaFunc()

		{

			alphaTestEnabled = false;

			CurrentShader.SetAlphaTest(false);

        }



		/// <summary>Restores the OpenGL alpha function to it's previous state</summary>

		public void RestoreAlphaFunc()

		{

			if (alphaTestEnabled)

			{

				CurrentShader.SetAlphaTest(true);

				CurrentShader.SetAlphaFunction(alphaFuncComparison, alphaFuncValue);

            }

			else

			{

				CurrentShader.SetAlphaTest(false);

            }

		}



		/// <summary>Gets whether alpha-to-coverage may be used, i.e. multisampled rendering is active.</summary>

		/// <remarks>

		/// Alpha-to-coverage converts the fragment alpha into a per-sample coverage mask. This

		/// smooths the silhouettes of clipped (colour-keyed / binary alpha) textures without

		/// blending their colour against the transparent key colour. It has no effect when only

		/// one sample is present, which is harmless as nearest filtering already yields a

		/// strictly binary alpha there.

		/// </remarks>

		public bool AlphaToCoverageAvailable

		{

			get

			{

				int samples = 0;

				try

				{

					// GL_SAMPLES returns the sample count of the current draw framebuffer.

					// Queried every time rather than cached: the sample count changes when the

					// window is recreated or the antialiasing option is toggled, and a stale

					// value would permanently enable or disable alpha-to-coverage.

					samples = SilkGl.Context.GetInteger(GetPName.Samples);

				}

				catch

				{

					samples = 0;

				}

				return samples > 1;

			}

		}



		/// <summary>

		/// Begins drawing clipped (alpha-tested) geometry with alpha-to-coverage enabled.

		/// </summary>

		/// <returns>

		/// A token to pass to <see cref="EndAlphaToCoverage"/>, or <c>false</c> if alpha-to-coverage

		/// is unavailable and nothing was changed.

		/// </returns>

		public bool BeginAlphaToCoverage()

		{

			if (!AlphaToCoverageAvailable)

			{

				return false;

			}



			alphaToCoveragePreviousAlphaTestEnabled = alphaTestEnabled;

			alphaToCoveragePreviousCompare = alphaFuncComparison;

			alphaToCoveragePreviousValue = alphaFuncValue;



			SilkGl.Context.Enable(EnableCap.SampleAlphaToCoverage);

			alphaToCoverageActive = true;

			CurrentShader.SetAlphaToCoverage(true);

			// With alpha-to-coverage, fragment alpha drives per-sample coverage directly, so the

			// hard alpha test must be removed: otherwise the bilinear-filtering ramp at the edge

			// of a clipped texture would be discarded before coverage is computed. Clipping of

			// fully clear texels is instead guaranteed by the discard in the sharpened

			// alpha-to-coverage path of the fragment shader.

			UnsetAlphaFunc();

			return true;

		}



		/// <summary>Ends alpha-to-coverage drawing started by <see cref="BeginAlphaToCoverage"/>.</summary>

		/// <param name="token">The token returned by <see cref="BeginAlphaToCoverage"/>.</param>

		public void EndAlphaToCoverage(bool token)

		{

			if (!token)

			{

				return;

			}



			SilkGl.Context.Disable(EnableCap.SampleAlphaToCoverage);

			alphaToCoverageActive = false;

			CurrentShader.SetAlphaToCoverage(false);



			if (alphaToCoveragePreviousAlphaTestEnabled)

			{

				SetAlphaFunc(alphaToCoveragePreviousCompare, alphaToCoveragePreviousValue);

			}

			else

			{

				UnsetAlphaFunc();

			}

		}



		/// <summary>

		/// Temporarily disables alpha-to-coverage for a draw that attenuates by blending rather

		/// than by coverage (e.g. cross-fading or nighttime textures). Applying coverage masking

		/// on top of blending would attenuate those fragments twice.

		/// </summary>

		/// <returns><c>true</c> if alpha-to-coverage was active and has been suspended; otherwise <c>false</c>.</returns>

		public bool SuspendAlphaToCoverage()

		{

			if (!alphaToCoverageActive)

			{

				return false;

			}



			SilkGl.Context.Disable(EnableCap.SampleAlphaToCoverage);

			alphaToCoverageActive = false;

			CurrentShader.SetAlphaToCoverage(false);

			return true;

		}



		/// <summary>Restores alpha-to-coverage after a call to <see cref="SuspendAlphaToCoverage"/> returned <c>true</c>.</summary>

		public void RestoreAlphaToCoverage()

		{

			SilkGl.Context.Enable(EnableCap.SampleAlphaToCoverage);

			alphaToCoverageActive = true;

			CurrentShader.SetAlphaToCoverage(true);

		}





		// Cached object state and matrices for shader drawing

		protected internal ObjectState lastObjectState;

		private Matrix4D lastModelMatrix;

		private Matrix4D lastModelViewMatrix;

		private bool sendToShader;



		/// <summary>

		/// Controls the batching of alpha (blended) faces:

		/// 0 - every alpha face is drawn individually,

		/// 1 - only faces whose blending cannot depend upon the draw order are batched,

		/// 2 - every batchable face is batched, at the cost of an approximate back to front order.

		/// </summary>

		public int OptionAlphaInstancing = 1;

		/// <summary>The number of primitive batches (draw calls) issued for opaque faces by the last call to RenderOpaqueFaces</summary>

		public int OpaqueDrawCalls;

		/// <summary>The number of primitive batches (draw calls) issued for alpha faces by the alpha pass of the current frame</summary>

		public int AlphaDrawCalls;

		/// <summary>The total number of draw calls issued by all shadow cascades of the current frame</summary>

		public int ShadowDrawCalls;

		/// <summary>Shadow draw calls issued through the per-object fallback path</summary>

		public int ShadowFallbackDrawCalls;

		/// <summary>Shadow draw calls issued through the instanced batching path</summary>

		public int ShadowInstancedDrawCalls;

		/// <summary>The number of unique meshes contributing to the visible opaque faces</summary>

		public int OpaqueUniqueMeshes;

		/// <summary>The maximum number of instances drawn in a single instanced batch (must match the uInstanceMatricies array size in default.vert)</summary>

		private const int MaxInstancesPerBatch = 256;

		/// <summary>The OpenGL uniform buffer used to pass per-instance modelview matrices to the shader</summary>

		private int instanceMatrixBuffer;

		/// <summary>Scratch buffer holding the packed per-instance modelview matrices</summary>

		private readonly float[] instanceMatrixData = new float[MaxInstancesPerBatch * 16];



		// Reused scratch collections to avoid per-frame batching allocations.

		private readonly Dictionary<Mesh, List<ObjectState>> opaqueInstancesByMesh = new Dictionary<Mesh, List<ObjectState>>();

		private readonly Dictionary<Mesh, HashSet<ObjectState>> opaqueSeenByMesh = new Dictionary<Mesh, HashSet<ObjectState>>();

		private readonly Dictionary<Mesh, byte> opaqueBlendByMesh = new Dictionary<Mesh, byte>();

		private readonly HashSet<Mesh> opaqueIneligibleMeshes = new HashSet<Mesh>();

		private readonly Dictionary<Mesh, List<MeshFace>> opaqueBatchedFaces = new Dictionary<Mesh, List<MeshFace>>();

		private readonly Dictionary<Mesh, HashSet<int>> opaqueBatchedFaceIndices = new Dictionary<Mesh, HashSet<int>>();

		private readonly List<FaceState> opaqueFallbackFaces = new List<FaceState>();

		private readonly HashSet<Mesh> opaqueFallbackMeshes = new HashSet<Mesh>();



		private readonly Dictionary<Mesh, List<ObjectState>> alphaInstancesByMesh = new Dictionary<Mesh, List<ObjectState>>();

		private readonly Dictionary<Mesh, HashSet<ObjectState>> alphaSeenByMesh = new Dictionary<Mesh, HashSet<ObjectState>>();

		private readonly Dictionary<Mesh, byte> alphaBlendByMesh = new Dictionary<Mesh, byte>();

		private readonly HashSet<Mesh> alphaIneligibleMeshes = new HashSet<Mesh>();

		private readonly Dictionary<Mesh, AlphaBatch> alphaBatchesByMesh = new Dictionary<Mesh, AlphaBatch>();

		private readonly Dictionary<Mesh, HashSet<int>> alphaBatchedFaceIndices = new Dictionary<Mesh, HashSet<int>>();

		private readonly List<FaceState> alphaFallbackFaces = new List<FaceState>();

		private readonly List<AlphaBatch> alphaSortedBatches = new List<AlphaBatch>();



		private readonly Dictionary<Mesh, List<ObjectState>> shadowInstancesByMesh = new Dictionary<Mesh, List<ObjectState>>();

		private readonly Dictionary<Mesh, HashSet<ObjectState>> shadowSeenByMesh = new Dictionary<Mesh, HashSet<ObjectState>>();

		private readonly HashSet<ObjectState> shadowIneligibleInstances = new HashSet<ObjectState>();

		private readonly HashSet<ObjectState> shadowSeenInstances = new HashSet<ObjectState>();

		private readonly Dictionary<Mesh, List<MeshFace>> shadowBatchedFaces = new Dictionary<Mesh, List<MeshFace>>();

		private readonly Dictionary<Mesh, HashSet<int>> shadowBatchedFaceIndices = new Dictionary<Mesh, HashSet<int>>();

		private readonly List<FaceState> shadowFallbackFaces = new List<FaceState>();

		private readonly Dictionary<ObjectState, List<MeshFace>> shadowFallbackByObject = new Dictionary<ObjectState, List<MeshFace>>();

		private int identityMatrixBuffer;

		private readonly List<ShadowDrawRange> shadowDrawRanges = new List<ShadowDrawRange>();



		// Clear the contents of pooled per-mesh collections but keep the entries, so the List/HashSet

		// objects themselves are reused across frames instead of being reallocated every frame.

		private static void ClearValues<TKey, TValue>(Dictionary<TKey, List<TValue>> dict)

		{

			foreach (List<TValue> value in dict.Values)

			{

				value.Clear();

			}

		}



		private static void ClearValues<TKey, TValue>(Dictionary<TKey, HashSet<TValue>> dict)

		{

			foreach (HashSet<TValue> value in dict.Values)

			{

				value.Clear();

			}

		}



		private static readonly Comparison<AlphaBatch> AlphaBatchDistanceCompare = (a, b) => b.NearestDistance.CompareTo(a.NearestDistance);

		private static readonly Comparison<MeshFace> MeshFaceIboCompare = (a, b) => a.IboStartIndex.CompareTo(b.IboStartIndex);



		/// <summary>A contiguous run of faces in a mesh's index buffer which can be drawn in a single call.</summary>

		private struct ShadowDrawRange

		{

			public int Start;

			public int Count;

			public int Material;

			public FaceFlags Flags;

			// Depth-relevant material state; equal keys can share a draw call.

			public int Alpha;

			public MaterialFlags MaterialFlags;

			public object Texture;

			public OpenGlTextureWrapMode Wrap;

		}



		/// <summary>Merges faces into contiguous index ranges that share a draw call.</summary>

		private static void BuildShadowDrawRanges(Mesh mesh, List<MeshFace> faces, List<ShadowDrawRange> ranges)

		{

			ranges.Clear();

			if (faces == null || faces.Count == 0)

			{

				return;

			}

			faces.Sort(MeshFaceIboCompare);

			ShadowDrawRange current = default(ShadowDrawRange);

			bool haveCurrent = false;

			bool currentMergeable = false;

			for (int i = 0; i < faces.Count; i++)

			{

				MeshFace face = faces[i];

				if (face.Vertices.Length == 0)

				{

					continue;

				}

				// All faces are triangulated on upload, so contiguous faces can share a range.

				bool mergeable = true;

				MeshMaterial material = mesh.Materials[face.Material];

				int alpha = material.Color.A;

				MaterialFlags matFlags = material.Flags & MaterialFlags.NoShadow;

				object tex = material.DaytimeTexture;

				OpenGlTextureWrapMode wrap = material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp;

				int end = face.IboStartIndex + face.IboCount;

				if (haveCurrent && currentMergeable && mergeable && (current.Flags & FaceFlags.Face2Mask) == (face.Flags & FaceFlags.Face2Mask)

					&& current.Alpha == alpha && current.MaterialFlags == matFlags

					&& current.Texture == tex && current.Wrap == wrap

					&& current.Start + current.Count == face.IboStartIndex)

				{

					current.Count = end - current.Start;

				}

				else

				{

					if (haveCurrent)

					{

						ranges.Add(current);

					}

					current = new ShadowDrawRange

					{

						Start = face.IboStartIndex,

						Count = face.IboCount,

						Material = face.Material,

						Flags = face.Flags,

						Alpha = alpha,

						MaterialFlags = matFlags,

						Texture = tex,

						Wrap = wrap

					};

					currentMergeable = mergeable;

					haveCurrent = true;

				}

			}

			if (haveCurrent)

			{

				ranges.Add(current);

			}

		}



		/// <summary>Draws a face using the current shader</summary>

		/// <param name="state">The FaceState to draw</param>

		/// <param name="isDebugTouchMode">Whether debug touch mode</param>

		public void RenderFace(FaceState state, bool isDebugTouchMode = false)

		{

			RenderFace(CurrentShader as Shader, state.Object, state.Face, isDebugTouchMode);

		}



		/// <summary>Draws a face using the specified shader and matrices</summary>

		/// <param name="shader">The shader to use</param>

		/// <param name="state">The ObjectState to draw</param>

		/// <param name="face">The Face within the ObjectState</param>

		/// <param name="modelMatrix">The model matrix to use</param>

		/// <param name="modelViewMatrix">The model-view matrix to use</param>

		public void RenderFace(Shader shader, ObjectState state, MeshFace face, Matrix4D modelMatrix, Matrix4D modelViewMatrix)

		{

			lastModelMatrix = modelMatrix;

			lastModelViewMatrix = modelViewMatrix;

			sendToShader = true;

			RenderFace(shader, state, face, false, true);

		}



		/// <summary>Draws a face using the specified shader</summary>

		/// <param name="shader">The shader to use</param>

		/// <param name="state">The ObjectState to draw</param>

		/// <param name="face">The Face within the ObjectState</param>

		/// <param name="debugTouchMode">Whether debug touch mode</param>

		/// <param name="screenSpace">Used when a forced matrix, for items which are in screen space not camera space</param>

		public void RenderFace(Shader shader, ObjectState state, MeshFace face, bool debugTouchMode = false, bool screenSpace = false)

		{

			if ((state != lastObjectState || state.Prototype.Dynamic) && !screenSpace)

			{

				lastModelMatrix = state.ModelMatrix * Camera.TranslationMatrix;

				lastModelViewMatrix = lastModelMatrix * CurrentViewMatrix;

				sendToShader = true;

			}



			if (state.Prototype.Mesh.Vertices.Length < 1)

			{

				return;

			}



			MeshMaterial material = state.Prototype.Mesh.Materials[face.Material];

			VertexArrayObject VAO = (VertexArrayObject)state.Prototype.Mesh.VAO;



			if (lastVAO != VAO.handle)

			{

				VAO.Bind();

				lastVAO = VAO.handle;

			}



			if (!OptionBackFaceCulling || (face.Flags & FaceFlags.Face2Mask) != 0)

			{

				SilkGl.Context.Disable(EnableCap.CullFace);

			}

			else if (OptionBackFaceCulling)

			{

				if ((face.Flags & FaceFlags.Face2Mask) == 0)

				{

					SilkGl.Context.Enable(EnableCap.CullFace);

				}

			}



			// model matricies

			if (state.Matricies != null && state.Matricies.Length > 0 && state != lastObjectState)

			{

				// n.b. if buffer has no data in it (matricies are of zero length), attempting to bind generates an InvalidValue

				shader.SetCurrentAnimationMatricies(state);

#pragma warning disable CS0618

				SilkGl.Context.BindBufferBase(BufferTargetARB.UniformBuffer, 0, state.MatrixBufferIndex);

#pragma warning restore CS0618

			}



			// matrix

			if (sendToShader)

			{

				shader.SetCurrentModelViewMatrix(lastModelViewMatrix);

				shader.SetCurrentTextureMatrix(state.TextureTranslation);

				sendToShader = false;

			}

			

			if (OptionWireFrame || debugTouchMode)

			{

				SilkGl.Context.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Line);

			}

			

			// lighting

			shader.SetMaterialFlags(material.Flags);

			if (OptionLighting)

			{

				if (material.Color != lastColor)

				{

					shader.SetMaterialAmbient(material.Color);

					shader.SetMaterialDiffuse(material.Color);

					shader.SetMaterialSpecular((material.Flags & MaterialFlags.Specular) != 0 ? material.SpecularColor : material.Color);

				}

				if ((material.Flags & MaterialFlags.Emissive) != 0)

				{

					shader.SetMaterialEmission(material.EmissiveColor);

				}



				shader.SetMaterialShininess(1.0f);

			}

			else

			{

				if (material.Color != lastColor)

				{

					shader.SetMaterialAmbient(material.Color);

				}

			}



			lastColor = material.Color;

			PrimitiveType drawMode = PrimitiveType.Triangles;



			// blend factor

			float distanceFactor;

			if (material.GlowAttenuationData != 0)

			{

				distanceFactor = (float)Glow.GetDistanceFactor(lastModelMatrix, state.Prototype.Mesh.Vertices, ref face, material.GlowAttenuationData);

			}

			else

			{

				distanceFactor = 1.0f;

			}



			float blendFactor = inv255 * state.DaytimeNighttimeBlend + 1.0f - Lighting.OptionLightingResultingAmount;

			if (blendFactor > 1.0)

			{

				blendFactor = 1.0f;

			}



			// daytime polygon

			{

				// texture

				// ReSharper disable once PossibleInvalidOperationException

				if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)material.WrapMode))

				{

					if (LastBoundTexture != material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode])

					{

						SilkGl.Context.BindTexture(TextureTarget.Texture2D,

							material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode].Name);

						LastBoundTexture = material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode];

					}

				}

				else

				{

					shader.DisableTexturing();

				}

				// Calculate the brightness of the poly to render

				float factor;

				if (material.BlendMode == MeshMaterialBlendMode.Additive)

				{

					//Additive blending- Full brightness

					factor = 1.0f;

					SilkGl.Context.Enable(EnableCap.Blend);

					SilkGl.Context.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);

					shader.SetFog(false);

				}

				else if (material.NighttimeTexture == null || material.NighttimeTexture == material.DaytimeTexture)

				{

					//No nighttime texture or both are identical- Darken the polygon to match the light conditions

					factor = 1.0f - 0.7f * blendFactor;

				}

				else

				{

					//Valid nighttime texture- Blend the two textures by DNB at max brightness

					factor = 1.0f;

				}

				shader.SetBrightness(factor);



				float alphaFactor = distanceFactor;

				if (material.NighttimeTexture != null && (material.Flags & MaterialFlags.CrossFadeTexture) != 0)

				{

					alphaFactor *= 1.0f - blendFactor;

				}



				shader.SetOpacity(inv255 * material.Color.A * alphaFactor);



				/*

				 * Cross-fading materials attenuate the daytime texture by opacity, which is

				 * meant to be resolved by blending, not by coverage masking. Alpha-to-coverage

				 * would turn the partial opacity into a dithered stipple, so suspend it and

				 * fall back to the hard clip for this draw. RestoreAlphaFunc returns the alpha

				 * test to the disabled state of the alpha-to-coverage window.

				 */

				bool crossFading = alphaFactor < 1.0f && material.NighttimeTexture != null && (material.Flags & MaterialFlags.CrossFadeTexture) != 0;

				bool a2cSuspended = false;

				if (crossFading)

				{

					a2cSuspended = SuspendAlphaToCoverage();

					if (a2cSuspended)

					{

						// Set directly on the shader (as the nighttime polygon below does) so

						// the saved alpha func state is untouched.

						shader.SetAlphaTest(true);

						shader.SetAlphaFunction(AlphaFunction.Greater, 0.9f);

					}

				}



				// render polygon

				VAO.Draw(drawMode, face.IboStartIndex, face.IboCount);



				if (a2cSuspended)

				{

					RestoreAlphaFunc();

					RestoreAlphaToCoverage();

				}

			}



			// nighttime polygon

			if (blendFactor != 0 && material.NighttimeTexture != null && material.NighttimeTexture != material.DaytimeTexture && currentHost.LoadTexture(ref material.NighttimeTexture, (OpenGlTextureWrapMode)material.WrapMode))

			{

				// texture

				if (LastBoundTexture != material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode])

				{

					SilkGl.Context.BindTexture(TextureTarget.Texture2D, material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode].Name);

					LastBoundTexture = material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode];

				}





				SilkGl.Context.Enable(EnableCap.Blend);



				/*

				 * This draw attenuates by blending; coverage masking on top would darken and

				 * stipple the result, so suspend alpha-to-coverage for its duration. The

				 * alpha test set below provides the clip as before.

				 */

				bool a2cSuspendedNight = SuspendAlphaToCoverage();



				// alpha test

				shader.SetAlphaTest(true);

				shader.SetAlphaFunction(AlphaFunction.Greater, 0.0f);

				

				// blend mode

				float alphaFactor = distanceFactor * blendFactor;



				shader.SetOpacity(inv255 * material.Color.A * alphaFactor);



				// render polygon

				VAO.Draw(drawMode, face.IboStartIndex, face.IboCount);

				RestoreBlendFunc();

				RestoreAlphaFunc();

				if (a2cSuspendedNight)

				{

					RestoreAlphaToCoverage();

				}

			}





			// normals

			if (OptionNormals)

			{

				shader.DisableTexturing();

				shader.SetBrightness(1.0f);

				shader.SetOpacity(1.0f);

				Mesh normalsMesh = state.Prototype.Mesh;

				if (normalsMesh.NormalsVAO == null)

				{

					// Build the normals VAO lazily on first use to avoid holding a duplicate vertex buffer in RAM

					VAOExtensions.CreateNormalsVAO(normalsMesh, state.Prototype.Dynamic, DefaultShader.VertexLayout, this);

				}

				VertexArrayObject normalsVao = (VertexArrayObject)normalsMesh.NormalsVAO;

				if (normalsVao != null && face.IboStartIndex == 0)

				{

					// Draw all normals for this mesh in a single call (the normals VAO is a contiguous list of line pairs).

					// Solid purple overlay: disable lighting and force a white, emissive material so the shader

					// outputs the baked per-vertex purple colour unchanged (finalColor *= oLightResult == white).

					shader.SetIsLight(false);

					shader.SetMaterialAmbient(Color32.White);

					shader.SetMaterialFlags(MaterialFlags.Emissive);

					normalsVao.Bind();

					lastVAO = normalsVao.handle;

					normalsVao.DrawArrays(PrimitiveType.Lines, 0, normalsMesh.Vertices.Length > 0 ? normalsMesh.Faces.Sum(f => f.Vertices.Length) * 2 : 0);

					shader.SetIsLight(OptionLighting);

					shader.SetMaterialFlags(material.Flags);

					shader.SetMaterialAmbient(material.Color);

				}

			}



			// finalize

			if (material.BlendMode == MeshMaterialBlendMode.Additive)

			{

				RestoreBlendFunc();

				shader.SetFog(Fog.Enabled);

			}

			if (OptionWireFrame || debugTouchMode)

			{

				SilkGl.Context.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Fill);

			}

			lastObjectState = state;

		}



		/// <summary>Renders the rail path overlay using the line shader.</summary>

		/// <param name="keys">The rail keys to render.</param>

		public void RenderRailPaths(IEnumerable<int> keys)

		{

			if (LineShader == null)

			{

				if (lineShaderFailed)

				{

					return;

				}



				try

				{

					LineShader = new LineShader(this);

				}

				catch (Exception ex)

				{

					// A broken rail path shader must not take the renderer down

					lineShaderFailed = true;

					fileSystem?.AppendToLogFile("ERROR: Disabling rail path rendering after the following exception: " + ex);

					currentHost.AddMessage(MessageType.Error, false, "Rail paths have been disabled after an error: " + ex.Message);

					return;

				}

			}



			LineShader.Activate();

			LineShader.SetCurrentProjectionMatrix(CurrentProjectionMatrix);

			/*

			 * Matches the fixed-function setup this replaces: load the view matrix, then

			 * multiply by the camera translation. The shader negates Z to match the

			 * convention used by the other world-space shaders.

			 */

			LineShader.SetCurrentModelViewMatrix(Camera.TranslationMatrix * CurrentViewMatrix);



			foreach (int key in keys)

			{

				if (trackColors.TryGetValue(key, out RailPath path))

				{

					path.Render();

				}

			}



			LineShader.Deactivate();

			/*

			 * Deactivate does not clear CurrentShader, and the rest of the frame expects

			 * the default shader to be current even while it is not bound (alpha

			 * functions and ResetOpenGlState are applied through it).

			 */

			CurrentShader = DefaultShader;

		}



		/// <summary>Draws the normals overlay for a whole instanced batch in a single call.</summary>

		/// <remarks>Batched meshes are never dynamic, so the lazily built normals VAO stays valid for the batch.</remarks>

		private void DrawNormalsInstanced(Mesh mesh, int instanceCount)

		{

			if (!OptionNormals || mesh == null || instanceCount <= 0 || mesh.Vertices.Length == 0)

			{

				return;

			}



			if (mesh.NormalsVAO == null)

			{

				VAOExtensions.CreateNormalsVAO(mesh, false, DefaultShader.VertexLayout, this);

			}



			if (!(mesh.NormalsVAO is VertexArrayObject normalsVao))

			{

				return;

			}



			Shader shader = DefaultShader;

			shader.DisableTexturing();

			shader.SetBrightness(1.0f);

			shader.SetOpacity(1.0f);

			shader.SetIsLight(false);

			shader.SetMaterialAmbient(Color32.White);

			shader.SetMaterialFlags(MaterialFlags.Emissive);



			normalsVao.Bind();

			lastVAO = normalsVao.handle;

			normalsVao.DrawArraysInstanced(PrimitiveType.Lines, 0, mesh.Faces.Sum(f => f.Vertices.Length) * 2, instanceCount);



			shader.SetIsLight(OptionLighting);

			shader.SetMaterialFlags(MaterialFlags.None);

			shader.SetMaterialAmbient(Color32.White);

		}



		/// <summary>

		/// Draws the supplied opaque faces, batching all instances which share a mesh into a single instanced

		/// draw call per (mesh, face) where this is provably safe.

		/// </summary>

		/// <remarks>

		/// BVE5/BVE6 routes place thousands of copies of the same structure (rails, sleepers, ballast, catenary)

		/// along the track. Optimisation collapses each prototype to one face per material, but the renderer still

		/// issues one draw call per placed instance. This method collapses those instances into instanced draws.

		/// Faces which cannot be batched safely- glow attenuation, animation matrices, per-instance texture

		/// translation, mixed day/night blend, single instances or debug overlays- fall back to the original

		/// one-draw-per-face path, so output is identical when batching is not possible.

		/// </remarks>

		public void RenderOpaqueFaces(List<FaceState> opaqueFaces)

		{

			if (opaqueFaces == null || opaqueFaces.Count == 0)

			{

				return;

			}



			if (OptionWireFrame || opaqueFaces.Count < 2)

			{

				foreach (FaceState face in opaqueFaces)

				{

					OpaqueDrawCalls++;

					face.Draw();

				}



				return;

			}



			// Group the visible instances (one ObjectState per placed object) by the mesh they share.

			// Derived from the supplied opaque faces so that it stays consistent with the caller's snapshot.

			ClearValues(opaqueInstancesByMesh);

			ClearValues(opaqueSeenByMesh);

			opaqueIneligibleMeshes.Clear();

			Dictionary<Mesh, List<ObjectState>> instancesByMesh = opaqueInstancesByMesh;

			Dictionary<Mesh, HashSet<ObjectState>> seenByMesh = opaqueSeenByMesh;

			Dictionary<Mesh, byte> blendByMesh = opaqueBlendByMesh;

			HashSet<Mesh> ineligibleMeshes = opaqueIneligibleMeshes;



			foreach (FaceState face in opaqueFaces)

			{

				ObjectState state = face.Object;



				if (state?.Prototype?.Mesh == null || state.Prototype.Mesh.VAO == null)

				{

					continue;

				}



				Mesh mesh = state.Prototype.Mesh;



				if ((state.Matricies != null && state.Matricies.Length > 0) || !IsIdentityMatrix(state.TextureTranslation))

				{

					// The per-instance state which is not carried by the model matrix differs from the rest of the batch

					ineligibleMeshes.Add(mesh);

					continue;

				}



				if (!instancesByMesh.TryGetValue(mesh, out List<ObjectState> list))

				{

					list = new List<ObjectState>();

					instancesByMesh.Add(mesh, list);

					seenByMesh.Add(mesh, new HashSet<ObjectState>());

				}

				if (blendByMesh.TryGetValue(mesh, out byte prevBlend) && prevBlend != state.DaytimeNighttimeBlend)

				{

					// The day/night blend is a uniform, so a differing value cannot share a batch

					ineligibleMeshes.Add(mesh);

				}

				blendByMesh[mesh] = state.DaytimeNighttimeBlend;



				if (seenByMesh[mesh].Add(state))

				{

					list.Add(state);

				}

			}



			// Partition the visible opaque faces into batches (sharing a mesh) and the remainder.

			// Every placed instance contributes the same set of faces, so each face must only be

			// collected once per mesh- IboStartIndex uniquely identifies a face within its mesh.

			ClearValues(opaqueBatchedFaces);

			ClearValues(opaqueBatchedFaceIndices);

			opaqueFallbackFaces.Clear();

			opaqueFallbackMeshes.Clear();

			Dictionary<Mesh, List<MeshFace>> batchedFaces = opaqueBatchedFaces;

			Dictionary<Mesh, HashSet<int>> batchedFaceIndices = opaqueBatchedFaceIndices;

			List<FaceState> fallbackFaces = opaqueFallbackFaces;

			HashSet<Mesh> fallbackMeshes = opaqueFallbackMeshes;



			foreach (FaceState face in opaqueFaces)

			{

				Mesh mesh = face.Object?.Prototype?.Mesh;



				if (mesh == null || ineligibleMeshes.Contains(mesh) || !instancesByMesh.TryGetValue(mesh, out List<ObjectState> instances) || instances.Count < 2 || !CanBatchFace(mesh, face.Face))

				{

					fallbackFaces.Add(face);



					if (mesh != null)

					{

						fallbackMeshes.Add(mesh);

					}



					continue;

				}



				if (!batchedFaces.TryGetValue(mesh, out List<MeshFace> faces))

				{

					faces = new List<MeshFace>();

					batchedFaces.Add(mesh, faces);

					batchedFaceIndices.Add(mesh, new HashSet<int>());

				}



				if (batchedFaceIndices[mesh].Add(face.Face.IboStartIndex))

				{

					faces.Add(face.Face);

				}

			}



			foreach (FaceState face in fallbackFaces)

			{

				OpaqueDrawCalls++;

				face.Draw();

			}



			OpaqueUniqueMeshes = batchedFaces.Count + fallbackMeshes.Count;



			if (batchedFaces.Count == 0)

			{

				return;

			}



			EnsureInstanceMatrixBuffer();



			Shader shader = DefaultShader;

			shader.SetInstanced(true);

			// Batched faces only share a batch when their texture translation is identity

			shader.SetCurrentTextureMatrix(Matrix4D.Identity);

			// The uniform modelview matrices are unused while instancing, so ensure they are recomputed afterwards

			lastObjectState = null;



			try

			{

				foreach (KeyValuePair<Mesh, List<MeshFace>> batch in batchedFaces)

				{

					List<ObjectState> instances = instancesByMesh[batch.Key];

					byte daytimeNighttimeBlend = blendByMesh[batch.Key];



					for (int start = 0; start < instances.Count; start += MaxInstancesPerBatch)

					{

						int count = Math.Min(MaxInstancesPerBatch, instances.Count - start);

						UploadInstanceMatrices(instances, start, count);



						foreach (MeshFace face in batch.Value)

						{

							OpaqueDrawCalls += DrawFaceInstanced(shader, instances[start], face, count, daytimeNighttimeBlend);

						}



						DrawNormalsInstanced(batch.Key, count);

					}

				}

			}

			finally

			{

				shader.SetInstanced(false);

				lastObjectState = null;

			}

		}



		/// <summary>

		/// Renders the supplied faces into the shadow map, batching instances which share a mesh into

		/// instanced draw calls where this is provably safe. Visually equivalent to the per-face path.

		/// </summary>

		public void RenderShadowFaces(ShadowDepthShader shader, IEnumerable<FaceState> faces, double maxDistanceSquared, ref int lastVAO)

		{

			IList<FaceState> faceList = faces is IList<FaceState> list ? list : new List<FaceState>(faces);



			if (OptionWireFrame || faceList.Count < 2)

			{

				RenderShadowFacesFallback(shader, faceList, maxDistanceSquared, ref lastVAO);

				return;

			}



			Vector3 cameraPos = Camera.AbsolutePosition;



			ClearValues(shadowInstancesByMesh);

			ClearValues(shadowSeenByMesh);

			shadowIneligibleInstances.Clear();

			shadowSeenInstances.Clear();

			Dictionary<Mesh, List<ObjectState>> instancesByMesh = shadowInstancesByMesh;

			Dictionary<Mesh, HashSet<ObjectState>> seenByMesh = shadowSeenByMesh;

			HashSet<ObjectState> ineligibleInstances = shadowIneligibleInstances;

			HashSet<ObjectState> seenInstances = shadowSeenInstances;



			// First pass: collect the instances which can be batched, applying the per-cascade distance cull.

			foreach (FaceState face in faceList)

			{

				ObjectState state = face?.Object;

				if (state?.Prototype?.Mesh == null || state.Prototype.Mesh.VAO == null || state.DisableShadowCasting)

				{

					continue;

				}



				if (maxDistanceSquared < double.MaxValue)

				{

					double dx = state.WorldPosition.X - cameraPos.X;

					double dy = state.WorldPosition.Y - cameraPos.Y;

					double dz = state.WorldPosition.Z - cameraPos.Z;

					if (dx * dx + dy * dy + dz * dz > maxDistanceSquared)

					{

						continue;

					}

				}



				Mesh mesh = state.Prototype.Mesh;



				if (seenInstances.Add(state))

				{

					// Only the animated object itself must fall back, not every object sharing its mesh.

					if (state.Matricies != null && state.Matricies.Length > 0 && !HasIdentityMatricies(state))

					{

						ineligibleInstances.Add(state);

					}

					else

					{

						if (!instancesByMesh.TryGetValue(mesh, out List<ObjectState> list2))

						{

							list2 = new List<ObjectState>();

							instancesByMesh.Add(mesh, list2);

							seenByMesh.Add(mesh, new HashSet<ObjectState>());

						}



						if (seenByMesh[mesh].Add(state))

						{

							list2.Add(state);

						}

					}

				}

			}



			// Partition the faces into batches (sharing a mesh) and the remainder.

			ClearValues(shadowBatchedFaces);

			ClearValues(shadowBatchedFaceIndices);

			shadowFallbackFaces.Clear();

			Dictionary<Mesh, List<MeshFace>> batchedFaces = shadowBatchedFaces;

			Dictionary<Mesh, HashSet<int>> batchedFaceIndices = shadowBatchedFaceIndices;

			List<FaceState> fallbackFaces = shadowFallbackFaces;



			foreach (FaceState face in faceList)

			{

				ObjectState state = face?.Object;

				Mesh mesh = state?.Prototype?.Mesh;



				if (mesh == null || ineligibleInstances.Contains(state) || !instancesByMesh.TryGetValue(mesh, out List<ObjectState> instances) || instances.Count < 2)

				{

					fallbackFaces.Add(face);

					continue;

				}



				if (face.Face.Material < 0 || face.Face.Material >= mesh.Materials.Length)

				{

					fallbackFaces.Add(face);

					continue;

				}



				MeshMaterial material = mesh.Materials[face.Face.Material];

				if ((material.Flags & MaterialFlags.NoShadow) != 0 || material.BlendMode == MeshMaterialBlendMode.Additive)

				{

					fallbackFaces.Add(face);

					continue;

				}



				if (face.Face.Vertices.Length == 0)

				{

					fallbackFaces.Add(face);

					continue;

				}



				if (!batchedFaces.TryGetValue(mesh, out List<MeshFace> faces2))

				{

					faces2 = new List<MeshFace>();

					batchedFaces.Add(mesh, faces2);

					batchedFaceIndices.Add(mesh, new HashSet<int>());

				}



				if (batchedFaceIndices[mesh].Add(face.Face.IboStartIndex))

				{

					faces2.Add(face.Face);

				}

			}



			// Draw the faces which cannot be batched individually, exactly as the original path.

			RenderShadowFacesFallback(shader, fallbackFaces, maxDistanceSquared, ref lastVAO);



			if (batchedFaces.Count == 0)

			{

				return;

			}



			EnsureInstanceMatrixBuffer();

			BindIdentityMatrixBuffer();



			shader.SetInstanced(true);

			shader.SetTextureMatrix(Matrix4D.Identity);

			lastObjectState = null;



			try

			{

				foreach (KeyValuePair<Mesh, List<MeshFace>> batch in batchedFaces)

				{

					Mesh mesh = batch.Key;

					List<ObjectState> instances = instancesByMesh[mesh];

					VertexArrayObject VAO = (VertexArrayObject)mesh.VAO;



					if (lastVAO != VAO.handle)

					{

						VAO.Bind();

						lastVAO = VAO.handle;

					}



					BuildShadowDrawRanges(mesh, batch.Value, shadowDrawRanges);



					for (int start = 0; start < instances.Count; start += MaxInstancesPerBatch)

					{

						int count = Math.Min(MaxInstancesPerBatch, instances.Count - start);

						UploadShadowInstanceMatrices(instances, start, count);



						foreach (ShadowDrawRange range in shadowDrawRanges)

						{

							MeshMaterial material = mesh.Materials[range.Material];



							if (OptionBackFaceCulling)

							{

								if ((range.Flags & FaceFlags.Face2Mask) != 0)

								{

									SilkGl.Context.Disable(EnableCap.CullFace);

								}

								else

								{

									SilkGl.Context.Enable(EnableCap.CullFace);

								}

							}



							if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)))

							{

								SilkGl.Context.ActiveTexture(TextureUnit.Texture0);

								SilkGl.Context.BindTexture(TextureTarget.Texture2D, material.DaytimeTexture.OpenGlTextures[(int)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)].Name);

								shader.SetHasTexture(true);

							}

							else

							{

								shader.SetHasTexture(false);

							}



							shader.SetAlphaCutoff(0.5f);

							shader.SetMaterialAlpha(material.Color.A / 255.0f);

							shader.SetMaterialFlags(material.Flags);



							VAO.DrawInstanced(GetPrimitiveType(range.Flags), range.Start, range.Count, count);

							ShadowDrawCalls++;

							ShadowInstancedDrawCalls++;

						}

					}

				}

			}

			finally

			{

				shader.SetInstanced(false);

				lastObjectState = null;

			}

		}



		/// <summary>Per-face fallback used by <see cref="RenderShadowFaces"/> when instancing is unavailable or unsafe.</summary>

		private void RenderShadowFacesFallback(ShadowDepthShader shader, IEnumerable<FaceState> faces, double maxDistanceSquared, ref int lastVAO)

		{

			Vector3 cameraPos = Camera.AbsolutePosition;



			// Group by object so per-object state is set once and faces merge into fewer draws.

			// ObjectState keys change every frame, so drop the old ones too.

			shadowFallbackByObject.Clear();

			foreach (FaceState faceState in faces)

			{

				FaceState face = faceState;

				if (face?.Object?.Prototype?.Mesh?.VAO == null || face.Object.DisableShadowCasting)

				{

					continue;

				}



				ObjectState st = face.Object;

				if (maxDistanceSquared < double.MaxValue)

				{

					double dx = st.WorldPosition.X - cameraPos.X;

					double dy = st.WorldPosition.Y - cameraPos.Y;

					double dz = st.WorldPosition.Z - cameraPos.Z;

					if (dx * dx + dy * dy + dz * dz > maxDistanceSquared)

					{

						continue;

					}

				}



				Mesh mesh = st.Prototype.Mesh;

				MeshMaterial material = mesh.Materials[face.Face.Material];

				if ((material.Flags & MaterialFlags.NoShadow) != 0 || material.BlendMode == MeshMaterialBlendMode.Additive || face.Face.Vertices.Length == 0)

				{

					continue;

				}



				if (!shadowFallbackByObject.TryGetValue(st, out List<MeshFace> objectFaces))

				{

					objectFaces = new List<MeshFace>();

					shadowFallbackByObject.Add(st, objectFaces);

				}

				objectFaces.Add(face.Face);

			}



			foreach (KeyValuePair<ObjectState, List<MeshFace>> entry in shadowFallbackByObject)

			{

				ObjectState st = entry.Key;

				Mesh mesh = st.Prototype.Mesh;



				shader.SetModelMatrix(st.ModelMatrix * Camera.TranslationMatrix);

				shader.SetTextureMatrix(st.TextureTranslation);



				if (st.Matricies != null && st.Matricies.Length > 0)

				{

					shader.SetCurrentAnimationMatricies(st);

					SilkGl.Context.BindBufferBase(BufferTargetARB.UniformBuffer, 0, st.MatrixBufferIndex);

				}



				VertexArrayObject vao = (VertexArrayObject)mesh.VAO;

				if (vao.handle != lastVAO)

				{

					vao.Bind();

					lastVAO = vao.handle;

				}



				BuildShadowDrawRanges(mesh, entry.Value, shadowDrawRanges);

				foreach (ShadowDrawRange range in shadowDrawRanges)

				{

					MeshMaterial material = mesh.Materials[range.Material];



					if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)))

					{

						SilkGl.Context.ActiveTexture(TextureUnit.Texture0);

						SilkGl.Context.BindTexture(TextureTarget.Texture2D, material.DaytimeTexture.OpenGlTextures[(int)(material.WrapMode ?? OpenGlTextureWrapMode.ClampClamp)].Name);

						shader.SetHasTexture(true);

					}

					else

					{

						shader.SetHasTexture(false);

					}



					shader.SetAlphaCutoff(0.5f);

					shader.SetMaterialAlpha(material.Color.A / 255.0f);

					shader.SetMaterialFlags(material.Flags);



					if (OptionBackFaceCulling)

					{

						if ((range.Flags & FaceFlags.Face2Mask) != 0)

						{

							SilkGl.Context.Disable(EnableCap.CullFace);

						}

						else

						{

							SilkGl.Context.Enable(EnableCap.CullFace);

						}

					}



					vao.Draw(GetPrimitiveType(range.Flags), range.Start, range.Count);

					ShadowDrawCalls++;

					ShadowFallbackDrawCalls++;

				}

			}

		}



		/// <summary>Packs and uploads world-space matrices for a range of shadow instances to the instance matrix buffer</summary>

		private void UploadShadowInstanceMatrices(IList<ObjectState> instances, int start, int count)

		{

			for (int i = 0; i < count; i++)

			{

				ObjectState state = instances[start + i];

				Matrix4D world = state.ModelMatrix * Camera.TranslationMatrix;

				int offset = i * 16;

				instanceMatrixData[offset] = (float)world.Row0.X;

				instanceMatrixData[offset + 1] = (float)world.Row0.Y;

				instanceMatrixData[offset + 2] = (float)world.Row0.Z;

				instanceMatrixData[offset + 3] = (float)world.Row0.W;

				instanceMatrixData[offset + 4] = (float)world.Row1.X;

				instanceMatrixData[offset + 5] = (float)world.Row1.Y;

				instanceMatrixData[offset + 6] = (float)world.Row1.Z;

				instanceMatrixData[offset + 7] = (float)world.Row1.W;

				instanceMatrixData[offset + 8] = (float)world.Row2.X;

				instanceMatrixData[offset + 9] = (float)world.Row2.Y;

				instanceMatrixData[offset + 10] = (float)world.Row2.Z;

				instanceMatrixData[offset + 11] = (float)world.Row2.W;

				instanceMatrixData[offset + 12] = (float)world.Row3.X;

				instanceMatrixData[offset + 13] = (float)world.Row3.Y;

				instanceMatrixData[offset + 14] = (float)world.Row3.Z;

				instanceMatrixData[offset + 15] = (float)world.Row3.W;

			}



			SilkGl.Context.BindBuffer(BufferTargetARB.UniformBuffer, instanceMatrixBuffer);

			SilkGl.Context.BufferSubData(BufferTargetARB.UniformBuffer, IntPtr.Zero, new IntPtr(count * 16 * sizeof(float)), instanceMatrixData);

			SilkGl.Context.BindBufferBase(BufferTargetARB.UniformBuffer, 1, instanceMatrixBuffer);

		}



		/// <summary>Checks whether every animation matrix of an object is identity</summary>

		private static bool HasIdentityMatricies(ObjectState state)

		{

			for (int i = 0; i < state.Matricies.Length; i++)

			{

				if (!IsIdentityMatrix(state.Matricies[i]))

				{

					return false;

				}

			}

			return true;

		}



		/// <summary>Binds a shared all-identity animation matrix UBO to binding 0</summary>

		private void BindIdentityMatrixBuffer()

		{

			if (identityMatrixBuffer == 0)

			{

				var identity = new Silk.NET.Maths.Matrix4X4<float>[128];

				for (int i = 0; i < identity.Length; i++)

				{

					identity[i] = Silk.NET.Maths.Matrix4X4<float>.Identity;

				}

				identityMatrixBuffer = (int)SilkGl.Context.GenBuffer();

				SilkGl.Context.BindBuffer(BufferTargetARB.UniformBuffer, identityMatrixBuffer);

				unsafe

				{

					SilkGl.Context.BufferData(BufferTargetARB.UniformBuffer, sizeof(Silk.NET.Maths.Matrix4X4<float>) * identity.Length, identity, BufferUsageARB.StaticDraw);

				}

			}

			SilkGl.Context.BindBufferBase(BufferTargetARB.UniformBuffer, 0, identityMatrixBuffer);

		}



		/// <summary>Checks whether a matrix is exactly the identity matrix</summary>

		private static bool IsIdentityMatrix(Matrix4D matrix)

		{

			return matrix.Row0.X == 1.0 && matrix.Row0.Y == 0.0 && matrix.Row0.Z == 0.0 && matrix.Row0.W == 0.0 &&

			       matrix.Row1.X == 0.0 && matrix.Row1.Y == 1.0 && matrix.Row1.Z == 0.0 && matrix.Row1.W == 0.0 &&

			       matrix.Row2.X == 0.0 && matrix.Row2.Y == 0.0 && matrix.Row2.Z == 1.0 && matrix.Row2.W == 0.0 &&

			       matrix.Row3.X == 0.0 && matrix.Row3.Y == 0.0 && matrix.Row3.Z == 0.0 && matrix.Row3.W == 1.0;

		}



		/// <summary>Checks whether a face can be drawn as part of an instanced batch</summary>

		private static bool CanBatchFace(Mesh mesh, MeshFace face)

		{

			if (face.Vertices.Length == 0 || face.Material < 0 || face.Material >= mesh.Materials.Length)

			{

				return false;

			}



			MeshMaterial material = mesh.Materials[face.Material];

			// Glow attenuation is derived per instance from the model matrix, so it cannot share a single batch

			return material.GlowAttenuationData == 0 && material.BlendMode != MeshMaterialBlendMode.Additive;

		}



		/// <summary>Creates the uniform buffer used to upload per-instance matrices, if it does not yet exist</summary>

		private void EnsureInstanceMatrixBuffer()

		{

			if (instanceMatrixBuffer != 0)

			{

				return;

			}



			instanceMatrixBuffer = (int)SilkGl.Context.GenBuffer();

			SilkGl.Context.BindBuffer(BufferTargetARB.UniformBuffer, instanceMatrixBuffer);

			SilkGl.Context.BufferData(BufferTargetARB.UniformBuffer, new IntPtr(MaxInstancesPerBatch * 16 * sizeof(float)), IntPtr.Zero, BufferUsageARB.DynamicDraw);

			SilkGl.Context.BindBuffer(BufferTargetARB.UniformBuffer, 0);

		}



		/// <summary>Packs and uploads the modelview matrices for a range of instances to the instance matrix buffer</summary>

		private void UploadInstanceMatrices(IList<ObjectState> instances, int start, int count)

		{

			for (int i = 0; i < count; i++)

			{

				ObjectState state = instances[start + i];

				Matrix4D modelView = state.ModelMatrix * Camera.TranslationMatrix * CurrentViewMatrix;

				int offset = i * 16;

				instanceMatrixData[offset] = (float)modelView.Row0.X;

				instanceMatrixData[offset + 1] = (float)modelView.Row0.Y;

				instanceMatrixData[offset + 2] = (float)modelView.Row0.Z;

				instanceMatrixData[offset + 3] = (float)modelView.Row0.W;

				instanceMatrixData[offset + 4] = (float)modelView.Row1.X;

				instanceMatrixData[offset + 5] = (float)modelView.Row1.Y;

				instanceMatrixData[offset + 6] = (float)modelView.Row1.Z;

				instanceMatrixData[offset + 7] = (float)modelView.Row1.W;

				instanceMatrixData[offset + 8] = (float)modelView.Row2.X;

				instanceMatrixData[offset + 9] = (float)modelView.Row2.Y;

				instanceMatrixData[offset + 10] = (float)modelView.Row2.Z;

				instanceMatrixData[offset + 11] = (float)modelView.Row2.W;

				instanceMatrixData[offset + 12] = (float)modelView.Row3.X;

				instanceMatrixData[offset + 13] = (float)modelView.Row3.Y;

				instanceMatrixData[offset + 14] = (float)modelView.Row3.Z;

				instanceMatrixData[offset + 15] = (float)modelView.Row3.W;

			}



			UploadInstanceMatrices(count);

		}



		/// <summary>Uploads the instance matrices currently packed in the staging array to the instance matrix buffer</summary>

		/// <param name="count">The number of matrices to upload</param>

		private void UploadInstanceMatrices(int count)

		{

			SilkGl.Context.BindBuffer(BufferTargetARB.UniformBuffer, instanceMatrixBuffer);

			SilkGl.Context.BufferSubData(BufferTargetARB.UniformBuffer, IntPtr.Zero, new IntPtr(count * 16 * sizeof(float)), instanceMatrixData);

#pragma warning disable CS0618

			SilkGl.Context.BindBufferBase(BufferTargetARB.UniformBuffer, 1, instanceMatrixBuffer);

#pragma warning restore CS0618

		}



		/// <summary>Draws a batch of marker cubes sharing a texture and an orientation in as few instanced calls as possible</summary>

		/// <param name="positions">The world-space positions of the markers</param>

		/// <param name="direction">The direction vector used for every marker</param>

		/// <param name="up">The up vector used for every marker</param>

		/// <param name="side">The side vector used for every marker</param>

		/// <param name="size">The size of every marker in metres</param>

		/// <param name="camera">The camera position</param>

		/// <param name="texture">The texture applied to every marker</param>

		/// <returns>The number of draw calls issued</returns>

		/// <remarks>Visually equivalent to calling Cube.Draw for every position (the positions are drawn in the same order), but the shader is

		/// reset and the texture loaded once per batch and the markers are drawn MaxInstancesPerBatch at a time.</remarks>

		public int DrawMarkerCubes(IList<Vector3> positions, Vector3 direction, Vector3 up, Vector3 side, double size, Vector3 camera, Texture texture)

		{

			if (positions == null || positions.Count == 0)

			{

				return 0;

			}



			DefaultShader.Activate();

			ResetShader(DefaultShader);

			DefaultShader.SetCurrentProjectionMatrix(CurrentProjectionMatrix);



			if (texture != null && currentHost.LoadTexture(ref texture, OpenGlTextureWrapMode.ClampClamp))

			{

				SilkGl.Context.BindTexture(TextureTarget.Texture2D, texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);

			}

			else

			{

				DefaultShader.DisableTexturing();

			}



			EnsureInstanceMatrixBuffer();



			Shader shader = DefaultShader;

			Matrix4D orientation = Matrix4D.Scale(size) * (Matrix4D)new Transformation(direction, up, side);

			int drawCalls = 0;

			shader.SetInstanced(true);

			// The uniform modelview matrices are unused whilst instancing, so ensure they are recomputed afterwards

			lastObjectState = null;



			try

			{

				for (int start = 0; start < positions.Count; start += MaxInstancesPerBatch)

				{

					int count = Math.Min(MaxInstancesPerBatch, positions.Count - start);



					for (int i = 0; i < count; i++)

					{

						Vector3 p = positions[start + i];

						Matrix4D modelView = orientation * Matrix4D.CreateTranslation(p.X - camera.X, p.Y - camera.Y, -p.Z + camera.Z) * CurrentViewMatrix;

						int offset = i * 16;

						instanceMatrixData[offset] = (float)modelView.Row0.X;

						instanceMatrixData[offset + 1] = (float)modelView.Row0.Y;

						instanceMatrixData[offset + 2] = (float)modelView.Row0.Z;

						instanceMatrixData[offset + 3] = (float)modelView.Row0.W;

						instanceMatrixData[offset + 4] = (float)modelView.Row1.X;

						instanceMatrixData[offset + 5] = (float)modelView.Row1.Y;

						instanceMatrixData[offset + 6] = (float)modelView.Row1.Z;

						instanceMatrixData[offset + 7] = (float)modelView.Row1.W;

						instanceMatrixData[offset + 8] = (float)modelView.Row2.X;

						instanceMatrixData[offset + 9] = (float)modelView.Row2.Y;

						instanceMatrixData[offset + 10] = (float)modelView.Row2.Z;

						instanceMatrixData[offset + 11] = (float)modelView.Row2.W;

						instanceMatrixData[offset + 12] = (float)modelView.Row3.X;

						instanceMatrixData[offset + 13] = (float)modelView.Row3.Y;

						instanceMatrixData[offset + 14] = (float)modelView.Row3.Z;

						instanceMatrixData[offset + 15] = (float)modelView.Row3.W;

					}



					UploadInstanceMatrices(count);

					Cube.DrawInstanced(count);

					drawCalls++;

				}

			}

			finally

			{

				shader.SetInstanced(false);

				lastObjectState = null;

			}



			return drawCalls;

		}



		/// <summary>Draws a single face for every instance in the currently uploaded batch</summary>

		/// <returns>The number of draw calls issued</returns>

		/// <remarks>Mirrors the per-face portion of RenderFace, minus the model matrix handling (supplied per instance) and glow/normals debug output (batched faces never use them).</remarks>

		private int DrawFaceInstanced(Shader shader, ObjectState representative, MeshFace face, int instanceCount, byte daytimeNighttimeBlend)

		{

			int drawCalls = 0;

			Mesh mesh = representative.Prototype.Mesh;

			MeshMaterial material = mesh.Materials[face.Material];

			VertexArrayObject VAO = (VertexArrayObject)mesh.VAO;



			if (lastVAO != VAO.handle)

			{

				VAO.Bind();

				lastVAO = VAO.handle;

			}



			if (!OptionBackFaceCulling || (face.Flags & FaceFlags.Face2Mask) != 0)

			{

				SilkGl.Context.Disable(EnableCap.CullFace);

			}

			else if ((face.Flags & FaceFlags.Face2Mask) == 0)

			{

				SilkGl.Context.Enable(EnableCap.CullFace);

			}



			// lighting

			shader.SetMaterialFlags(material.Flags);



			if (OptionLighting)

			{

				if (material.Color != lastColor)

				{

					shader.SetMaterialAmbient(material.Color);

					shader.SetMaterialDiffuse(material.Color);

					shader.SetMaterialSpecular((material.Flags & MaterialFlags.Specular) != 0 ? material.SpecularColor : material.Color);

				}



				if ((material.Flags & MaterialFlags.Emissive) != 0)

				{

					shader.SetMaterialEmission(material.EmissiveColor);

				}



				shader.SetMaterialShininess(1.0f);

			}

			else

			{

				if (material.Color != lastColor)

				{

					shader.SetMaterialAmbient(material.Color);

				}

			}



			lastColor = material.Color;

			PrimitiveType drawMode = PrimitiveType.Triangles;



			float blendFactor = inv255 * daytimeNighttimeBlend + 1.0f - Lighting.OptionLightingResultingAmount;



			if (blendFactor > 1.0)

			{

				blendFactor = 1.0f;

			}



			// daytime polygon

			{

				if (material.DaytimeTexture != null && currentHost.LoadTexture(ref material.DaytimeTexture, (OpenGlTextureWrapMode)material.WrapMode))

				{

					if (LastBoundTexture != material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode])

					{

						SilkGl.Context.BindTexture(TextureTarget.Texture2D, material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode].Name);

						LastBoundTexture = material.DaytimeTexture.OpenGlTextures[(int)material.WrapMode];

					}

				}

				else

				{

					shader.DisableTexturing();

				}



				float factor;



				if (material.BlendMode == MeshMaterialBlendMode.Additive)

				{

					factor = 1.0f;

					SilkGl.Context.Enable(EnableCap.Blend);

					SilkGl.Context.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);

					shader.SetFog(false);

				}

				else if (material.NighttimeTexture == null || material.NighttimeTexture == material.DaytimeTexture)

				{

					factor = 1.0f - 0.7f * blendFactor;

				}

				else

				{

					factor = 1.0f;

				}



				shader.SetBrightness(factor);

				float alphaFactor = 1.0f;

				if (material.NighttimeTexture != null && (material.Flags & MaterialFlags.CrossFadeTexture) != 0)

				{

					alphaFactor = 1.0f - blendFactor;

				}

				shader.SetOpacity(inv255 * material.Color.A * alphaFactor);



				drawCalls++;

				VAO.DrawInstanced(drawMode, face.IboStartIndex, face.IboCount, instanceCount);

			}



			// nighttime polygon

			if (blendFactor != 0 && material.NighttimeTexture != null && material.NighttimeTexture != material.DaytimeTexture && currentHost.LoadTexture(ref material.NighttimeTexture, (OpenGlTextureWrapMode)material.WrapMode))

			{

				if (LastBoundTexture != material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode])

				{

					SilkGl.Context.BindTexture(TextureTarget.Texture2D, material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode].Name);

					LastBoundTexture = material.NighttimeTexture.OpenGlTextures[(int)material.WrapMode];

				}



				SilkGl.Context.Enable(EnableCap.Blend);

				shader.SetAlphaTest(true);

				shader.SetAlphaFunction(AlphaFunction.Greater, 0.0f);

				shader.SetOpacity(inv255 * material.Color.A * blendFactor);



				drawCalls++;

				VAO.DrawInstanced(drawMode, face.IboStartIndex, face.IboCount, instanceCount);

				RestoreBlendFunc();

				RestoreAlphaFunc();

			}



			if (material.BlendMode == MeshMaterialBlendMode.Additive)

			{

				RestoreBlendFunc();

				shader.SetFog(Fog.Enabled);

			}



			return drawCalls;

		}



		/// <summary>Holds the state required to draw every instance of a mesh's faces within a single batched alpha pass</summary>

		private sealed class AlphaBatch

		{

			/// <summary>The mesh shared by every face and instance in the batch</summary>

			public Mesh Mesh;

			/// <summary>The distinct instances (placed objects) to draw, ordered from the farthest to the nearest</summary>

			public ObjectState[] Instances;

			/// <summary>The distinct faces of the mesh which are to be drawn</summary>

			public List<MeshFace> Faces;

			/// <summary>The distance of the nearest instance from the camera, used to order the batches themselves</summary>

			public double NearestDistance;

		}



		/// <summary>

		/// Draws the supplied alpha (blended) faces, batching every instance which shares a mesh into a single

		/// instanced draw call per (mesh, face).

		/// </summary>

		/// <param name="alphaFaces">The alpha faces to draw</param>

		/// <param name="opaqueCutoutPass">

		/// True when drawing the first pass of the intermediate / quality transparency modes, in which only fully

		/// opaque pixels are written and the draw order is therefore irrelevant.

		/// </param>

		/// <param name="qualityBlendPass">

		/// True when drawing the second pass of the intermediate / quality transparency modes, in which the alpha

		/// test is disabled for additively blended faces and the fully opaque pixels of every face are discarded.

		/// </param>

		/// <remarks>

		/// By default only faces whose blending cannot depend upon the draw order are batched (see

		/// <see cref="FaceState.AdditiveBlend"/> and <see cref="FaceState.BinaryAlpha"/>), so that the image is

		/// identical to the individual draw path. Everything else falls back to individual sorted draws.

		/// Batches are drawn back to front by their nearest instance, and the instances within a batch are

		/// themselves ordered back to front.

		/// </remarks>

		public void RenderAlphaFaces(List<FaceState> alphaFaces, bool opaqueCutoutPass = false, bool qualityBlendPass = false)

		{

			if (alphaFaces == null || alphaFaces.Count == 0)

			{

				return;

			}



			if (OptionAlphaInstancing == 0 || OptionWireFrame || alphaFaces.Count < 2)

			{

				foreach (FaceState face in alphaFaces)

				{

					if (opaqueCutoutPass && !IsAlphaCutoutFace(face.Object?.Prototype?.Mesh, face.Face))

					{

						// Not selected by this pass at all

						continue;

					}



					AlphaDrawCalls++;

					face.Draw();

				}



				return;

			}



			// Group the visible instances (one ObjectState per placed object) by the mesh they share

			ClearValues(alphaInstancesByMesh);

			ClearValues(alphaSeenByMesh);

			alphaIneligibleMeshes.Clear();

			Dictionary<Mesh, List<ObjectState>> instancesByMesh = alphaInstancesByMesh;

			Dictionary<Mesh, HashSet<ObjectState>> seenByMesh = alphaSeenByMesh;

			Dictionary<Mesh, byte> blendByMesh = alphaBlendByMesh;

			HashSet<Mesh> ineligibleMeshes = alphaIneligibleMeshes;



			foreach (FaceState face in alphaFaces)

			{

				ObjectState state = face.Object;



				if (state?.Prototype?.Mesh == null || state.Prototype.Mesh.VAO == null)

				{

					continue;

				}



				Mesh mesh = state.Prototype.Mesh;



				if ((state.Matricies != null && state.Matricies.Length > 0) || !IsIdentityMatrix(state.TextureTranslation))

				{

					ineligibleMeshes.Add(mesh);

					continue;

				}



				if (!instancesByMesh.TryGetValue(mesh, out List<ObjectState> list))

				{

					list = new List<ObjectState>();

					instancesByMesh.Add(mesh, list);

					seenByMesh.Add(mesh, new HashSet<ObjectState>());

				}

				if (blendByMesh.TryGetValue(mesh, out byte prevBlend) && prevBlend != state.DaytimeNighttimeBlend)

				{

					ineligibleMeshes.Add(mesh);

				}

				blendByMesh[mesh] = state.DaytimeNighttimeBlend;



				if (seenByMesh[mesh].Add(state))

				{

					list.Add(state);

				}

			}



			// Partition the alpha faces into batches (sharing a mesh) and the remainder

			double cameraX = Camera.AbsolutePosition.X;

			double cameraY = Camera.AbsolutePosition.Y;

			double cameraZ = Camera.AbsolutePosition.Z;

			alphaBatchesByMesh.Clear();

			alphaBatchedFaceIndices.Clear();

			alphaFallbackFaces.Clear();

			Dictionary<Mesh, AlphaBatch> batchesByMesh = alphaBatchesByMesh;

			Dictionary<Mesh, HashSet<int>> batchedFaceIndices = alphaBatchedFaceIndices;

			List<FaceState> fallbackFaces = alphaFallbackFaces;



			foreach (FaceState face in alphaFaces)

			{

				Mesh mesh = face.Object?.Prototype?.Mesh;



				// The first pass of the intermediate / quality modes only draws the fully opaque pixels of the

				// selected faces, so faces which it does not select are skipped entirely

				if (mesh == null || (opaqueCutoutPass && !IsAlphaCutoutFace(mesh, face.Face)))

				{

					continue;

				}



				if (!opaqueCutoutPass && !IsAlphaBatchingSafe(face, qualityBlendPass) && OptionAlphaInstancing < 2)

				{

					// Blended faces whose result depends upon the draw order must be drawn individually

					fallbackFaces.Add(face);

					continue;

				}



				if (ineligibleMeshes.Contains(mesh) || !instancesByMesh.TryGetValue(mesh, out List<ObjectState> instances) || instances.Count < 2 || !CanBatchAlphaFace(mesh, face.Face))

				{

					fallbackFaces.Add(face);

					continue;

				}



				if (!batchesByMesh.TryGetValue(mesh, out AlphaBatch batch))

				{

					// Build the ordered instance list for this mesh- instance order within a single draw call is

					// the order in which the GPU blends the instances, so the farthest must come first

					ObjectState[] batchInstances = instances.ToArray();

					double[] distances = new double[batchInstances.Length];

					double nearest = double.MaxValue;



					for (int i = 0; i < batchInstances.Length; i++)

					{

						double dx = batchInstances[i].WorldPosition.X - cameraX;

						double dy = batchInstances[i].WorldPosition.Y - cameraY;

						double dz = batchInstances[i].WorldPosition.Z - cameraZ;

						double d = dx * dx + dy * dy + dz * dz;

						distances[i] = d;



						if (d < nearest)

						{

							nearest = d;

						}

					}



					Array.Sort(distances, batchInstances);

					Array.Reverse(batchInstances);



					batch = new AlphaBatch

					{

						Mesh = mesh,

						Instances = batchInstances,

						Faces = new List<MeshFace>(),

						NearestDistance = nearest

					};



					batchesByMesh.Add(mesh, batch);

					batchedFaceIndices.Add(mesh, new HashSet<int>());

				}



				if (batchedFaceIndices[mesh].Add(face.Face.IboStartIndex))

				{

					batch.Faces.Add(face.Face);

				}

			}



			// Faces which cannot be batched (glow sprites, animated instances, meshes with a single instance)

			// are drawn individually, as before

			foreach (FaceState face in fallbackFaces)

			{

				if (qualityBlendPass)

				{

					// Mirrors the per-face handling of additively blended faces, which are drawn

					// without an alpha test. This also covers faces which could not be batched.

					Mesh mesh = face.Object?.Prototype?.Mesh;



					if (mesh != null && face.Face.Material >= 0 && face.Face.Material < mesh.Materials.Length && mesh.Materials[face.Face.Material].BlendMode == MeshMaterialBlendMode.Additive)

					{

						UnsetAlphaFunc();

					}

					else

					{

						SetAlphaFunc();

					}

				}



				AlphaDrawCalls++;

				face.Draw();

			}



			if (batchesByMesh.Count == 0)

			{

				return;

			}



			// Draw the batches themselves from the farthest to the nearest

			alphaSortedBatches.Clear();

			alphaSortedBatches.AddRange(batchesByMesh.Values);

			alphaSortedBatches.Sort(AlphaBatchDistanceCompare);

			List<AlphaBatch> sortedBatches = alphaSortedBatches;



			EnsureInstanceMatrixBuffer();



			Shader shader = DefaultShader;

			shader.SetInstanced(true);

			shader.SetCurrentTextureMatrix(Matrix4D.Identity);

			lastObjectState = null;



			try

			{

				for (int i = 0; i < sortedBatches.Count; i++)

				{

					AlphaBatch batch = sortedBatches[i];

					byte daytimeNighttimeBlend = blendByMesh[batch.Mesh];



					for (int start = 0; start < batch.Instances.Length; start += MaxInstancesPerBatch)

					{

						int count = Math.Min(MaxInstancesPerBatch, batch.Instances.Length - start);

						UploadInstanceMatrices(batch.Instances, start, count);



						foreach (MeshFace face in batch.Faces)

						{

							if (qualityBlendPass)

							{

								// Mirrors the caller's per-face handling of additively blended faces, which are

								// drawn without an alpha test. Set unconditionally, as drawing a nighttime polygon

								// restores the alpha function itself.

								if (batch.Mesh.Materials[face.Material].BlendMode == MeshMaterialBlendMode.Additive)

								{

									UnsetAlphaFunc();

								}

								else

								{

									SetAlphaFunc();

								}

							}



							AlphaDrawCalls += DrawFaceInstanced(shader, batch.Instances[start], face, count, daytimeNighttimeBlend);

						}



						DrawNormalsInstanced(batch.Mesh, count);

					}

				}

			}

			finally

			{

				shader.SetInstanced(false);

				lastObjectState = null;

			}

		}



		/// <summary>Checks whether batching an alpha face can be proven not to change the resulting image</summary>

		/// <param name="face">The face to check</param>

		/// <param name="qualityBlendPass">Whether the second pass of the intermediate / quality transparency modes is being drawn</param>

		private static bool IsAlphaBatchingSafe(FaceState face, bool qualityBlendPass)

		{

			if (face.AdditiveBlend)

			{

				// Additive blending is commutative, so the order never matters

				return true;

			}



			// A binary alpha contributes only fully opaque pixels, which the second pass of the intermediate /

			// quality modes discards, so the face cannot affect the image at all in that pass

			return qualityBlendPass && face.BinaryAlpha;

		}



		/// <summary>Checks whether an alpha face can be drawn as part of an instanced batch</summary>

		private static bool CanBatchAlphaFace(Mesh mesh, MeshFace face)

		{

			if (face.Vertices.Length == 0 || face.Material < 0 || face.Material >= mesh.Materials.Length)

			{

				return false;

			}



			// Glow attenuation is derived per instance from the model matrix, so it cannot share a batch

			return mesh.Materials[face.Material].GlowAttenuationData == 0;

		}



		/// <summary>Checks whether a face is drawn by the first pass of the intermediate / quality transparency modes</summary>

		/// <remarks>This must match the predicate used by the caller to select the faces for that pass</remarks>

		private static bool IsAlphaCutoutFace(Mesh mesh, MeshFace face)

		{

			if (mesh == null || face.Vertices.Length == 0 || face.Material < 0 || face.Material >= mesh.Materials.Length)

			{

				return false;

			}



			MeshMaterial material = mesh.Materials[face.Material];

			return material.BlendMode == MeshMaterialBlendMode.Normal && material.GlowAttenuationData == 0 && material.Color.A == 255;

		}



		/// <summary>Sets the current cursor (applied via the Silk mouse, when a Silk host is reporting one)</summary>

		/// <param name="newCursor">The new cursor; null resets to the OS default arrow</param>

		public void SetCursor(CursorImage newCursor)

		{

			SilkNet.SilkCursor.Apply(newCursor);

		}



		/// <summary>Sets the window state</summary>

		/// <param name="windowState">The new window state</param>

		public void SetWindowState(Silk.NET.Windowing.WindowState windowState)

		{

			if (SilkWindow != null)

			{

				SilkWindow.WindowState = windowState;

				if (windowState == Silk.NET.Windowing.WindowState.Fullscreen)

				{

					SilkWindow.Position = new Silk.NET.Maths.Vector2D<int>(0, 0);

				}

				return;

			}

		}



		/// <summary>All distinct resolutions offered by the Silk window's monitor (refresh rates collapsed)</summary>

		public System.Collections.Generic.List<Screens.ScreenResolution> GetAvailableResolutions()

		{

			System.Collections.Generic.List<Screens.ScreenResolution> resolutions = new System.Collections.Generic.List<Screens.ScreenResolution>();

			try

			{

				if (SilkWindow != null && SilkWindow.Monitor != null)

				{

					System.Collections.Generic.HashSet<long> seen = new System.Collections.Generic.HashSet<long>();

					foreach (Silk.NET.Windowing.VideoMode mode in SilkWindow.Monitor.GetAllVideoModes())

					{

						if (!mode.Resolution.HasValue)

						{

							continue;

						}

						Silk.NET.Maths.Vector2D<int> r = mode.Resolution.Value;

						long key = ((long)r.X << 32) | (uint)r.Y;

						if (seen.Add(key))

						{

							resolutions.Add(new Screens.ScreenResolution(r.X, r.Y));

						}

					}

				}

			}

			catch

			{

				// No monitor info (headless hosts): empty list.

			}

			return resolutions;

		}



		/// <summary>Switches the display mode to the given size (Win32; Silk has no runtime equivalent). False on failure.</summary>

		public bool TryChangeDisplayResolution(int width, int height)

		{

			return SilkNet.DisplayMode.TryChange(width, height);

		}



		/// <summary>Restores the display to its default mode</summary>

		public void RestoreDisplayResolution()

		{

			SilkNet.DisplayMode.Restore();

		}



		/// <summary>Sets the size of the window</summary>

		/// <param name="width">The new width</param>

		/// <param name="height">The new height</param>

		public void SetWindowSize(int width, int height)

		{

			if (SilkWindow != null)

			{

				SilkWindow.Size = new Silk.NET.Maths.Vector2D<int>(width, height);

			}

			Screen.Width = width;

			Screen.Height = height;



			if (SilkWindow != null)

			{

				try

				{

					Silk.NET.Windowing.VideoMode mode = SilkWindow.Monitor.VideoMode;

					if (mode.Resolution.HasValue && width == mode.Resolution.Value.X && height == mode.Resolution.Value.Y)

					{

						SetWindowState(Silk.NET.Windowing.WindowState.Maximized);

					}

				}

				catch

				{

					// No monitor info: windowed size stands.

				}

			}

		}



		public ConcurrentQueue<ThreadStart> RenderThreadJobs;



		/// <summary>This method is used during loading to run commands requiring an OpenGL context in the main render loop</summary>

		/// <param name="job">The OpenGL command</param>

		/// <param name="timeout">The timeout</param>

		public void RunInRenderThread(ThreadStart job, int timeout)

		{

			RenderThreadJobs.Enqueue(job);

			//Don't set the job to available until after it's been loaded into the queue

			RenderThreadJobWaiting = true;

			//Failsafe: If our job has taken more than the timeout, stop waiting for it

			//A missing texture is probably better than an infinite loadscreen

			lock (job)

			{

				Monitor.Wait(job, timeout);

			}

		}

	}

}

