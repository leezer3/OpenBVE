using System;

namespace OpenBveApi.Routes
{
	/// <summary>Represents the interface for loading routes. Plugins must implement this interface if they wish to expose routes.</summary>
	public abstract class RouteInterface {
		/// <summary>Called when the plugin is loaded.</summary>
		/// <param name="host">The host that loaded the plugin.</param>
		/// <param name="fileSystem">The filesystem from the host application</param>
		/// <param name="Options">The options supplied by the host program</param>
		/// <param name="trainManagerReference">A reference to the TrainManager in the host application</param>
		public virtual void Load(Hosts.HostInterface host, FileSystem.FileSystem fileSystem, BaseOptions Options, object trainManagerReference) { }
		
		/// <summary>Called when the plugin is unloaded.</summary>
		public virtual void Unload() { }
		
		/// <summary>Checks whether the plugin can load the specified route.</summary>
		/// <param name="path">The path to the file or folder that contains the route.</param>
		/// <returns>Whether the plugin can load the specified sound.</returns>
		public abstract bool CanLoadRoute(string path);

		/// <summary>Loads the specified route.</summary>
		/// <param name="path">The path to the file or folder that contains the route.</param>
		/// <param name="textEncoding">The user-selected encoding (if appropriate)</param>
		/// <param name="trainPath">The path to the selected train</param>
		/// <param name="objectPath">The base object folder path</param>
		/// <param name="soundPath">The base sound folder path</param>
		/// <param name="PreviewOnly">Whether this is a preview</param>
		/// <param name="route">Receives the route.</param>
		/// <returns>Whether loading the route was successful.</returns>
		public abstract bool LoadRoute(string path, System.Text.Encoding textEncoding, string trainPath, string objectPath, string soundPath, bool PreviewOnly, ref object route);

		/// <summary>Loads a route for the selection preview.</summary>
		/// <param name="path">The path to the file or folder that contains the route.</param>
		/// <param name="textEncoding">The user-selected encoding (if appropriate)</param>
		/// <param name="trainPath">The path to the selected train</param>
		/// <param name="objectPath">The base object folder path</param>
		/// <param name="soundPath">The base sound folder path</param>
		/// <param name="fullPreview">Whether the full route data is required, rather than just the details</param>
		/// <param name="route">Receives the route.</param>
		/// <returns>Whether loading the route was successful.</returns>
		public virtual bool LoadRoutePreview(string path, System.Text.Encoding textEncoding, string trainPath, string objectPath, string soundPath, bool fullPreview, ref object route)
		{
			// Plugins that can produce the details cheaply override this method.
			// The default is the normal preview parse, used for both detail modes.
			return LoadRoute(path, textEncoding, trainPath, objectPath, soundPath, true, ref route);
		}

		/// <summary>Returns the names of the route variants declared by the route file, or an empty array if it has none</summary>
		/// <param name="path">The path to the file or folder that contains the route.</param>
		/// <returns>The variant names, in declaration order.</returns>
		public virtual string[] GetRouteVariants(string path)
		{
			// Plugins whose route files can declare alternative variants override this method.
			return Array.Empty<string>();
		}

		/// <summary>The index of the route variant to load, as reported by GetRouteVariants, or -1 for the plugin default (random if variants carry weights)</summary>
		public int RouteVariantIndex = -1;

		/// <summary>Holds whether loading is currently in progress</summary>
		public bool IsLoading;

		/// <summary>The last exception encountered by the plugin</summary>
		public Exception LastException;
		
		/// <summary>Set if loading is to be cancelled</summary>
		public bool Cancel;

		/// <summary>Holds the current loading progress</summary>
		public double CurrentProgress;
	}
}
