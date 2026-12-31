using LibRender2;
using OpenBveApi;
using OpenBveApi.FileSystem;
using OpenBveApi.Hosts;

namespace TrainEditor2.Graphics
{
	internal class NewRenderer : BaseRenderer
	{
		public override void Initialize()
		{
			base.Initialize();

			LibRender2.SilkNet.SilkGl.Context?.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
		}

		public NewRenderer(HostInterface currentHost, BaseOptions CurrentOptions, FileSystem fileSystem) : base(currentHost, CurrentOptions, fileSystem)
		{
		}
	}
}
