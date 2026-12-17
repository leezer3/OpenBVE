
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OpenBveApi.Interface {
	public static partial class Translations {

		/// <summary>Loads all available language files from the specified folder</summary>
        public static void LoadLanguageFiles(string languageFolder)
        {
            LoadLanguageFiles(languageFolder, null);
        }

        /// <summary>Loads all available language files, fully loading the fallback and selected language.</summary>
        public static void LoadLanguageFiles(string languageFolder, string selectedLanguageCode) {
			if (AvailableNewLanguages.Count > 2)
			{
				// Don't re-load languages if already present, e.g. restart
				return;
			}
			if (!Directory.Exists(languageFolder))
			{
				MessageBox.Show(@"The default language files have been moved or deleted.", "", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				LoadEmbeddedLanguage();
				return;
			}
            try {
				string[] languageFiles = Directory.GetFiles(languageFolder, "*.xlf");
	            if (languageFiles.Length == 0)
	            {
		            MessageBox.Show(@"No valid language files were found.", "", MessageBoxButtons.OK, MessageBoxIcon.Warning);
					LoadEmbeddedLanguage();
		            return;
	            }
                foreach (string language in languageFiles) {
	                try
	                {
		                using (FileStream stream = new FileStream(language, FileMode.Open, FileAccess.Read))
		                {
			                string code = System.IO.Path.GetFileNameWithoutExtension(language);
			                AvailableNewLanguages.Add(code, new NewLanguage(stream, language, true));
		                }
	                }
	                catch
	                {
						//Corrupt language file? Just ignore
	                }
                }
	            // Priority order for the expensive full parse: en-US is always the fallback,
	            // then the player's selected language. Everything else loads on first use.
                NewLanguage fallbackLanguage;
                if (AvailableNewLanguages.TryGetValue("en-US", out fallbackLanguage))
                {
	                fallbackLanguage.EnsureFullyLoaded();
                }
                NewLanguage selectedLanguage;
                if (!string.IsNullOrEmpty(selectedLanguageCode) &&
                    AvailableNewLanguages.TryGetValue(selectedLanguageCode, out selectedLanguage))
                {
	                selectedLanguage.EnsureFullyLoaded();
                }
            } catch {
                MessageBox.Show(@"An error occured whilst attempting to load the default language files.");
	            LoadEmbeddedLanguage();
            }
        }

		/// <summary>Loads the embedded default language</summary>
		private static void LoadEmbeddedLanguage()
		{
			NewLanguage l = new NewLanguage(Resource.en_US);
			AvailableNewLanguages.Add("en-US", l);
			CurrentLanguageCode = "en-US";
		}

		/// <summary>Populates a list of languages in a combobox</summary>
		/// <param name="comboboxLanguages">The combobox to populate</param>
        public static void ListLanguages(ComboBox comboboxLanguages)
		{
			blockComboBox = true;
            comboboxLanguages.Items.Clear();

            foreach (KeyValuePair<string, NewLanguage> kvp in AvailableNewLanguages)
            {
	            comboboxLanguages.Items.Add(new KeyValuePair<string, string>(kvp.Key, kvp.Value.ToString()));
            }
            
            comboboxLanguages.DisplayMember = "Value";
            comboboxLanguages.ValueMember = "Key";
            //Load all available languages
	        int idx = -1;
			for (int i = 0; i < AvailableNewLanguages.Count; i++)
			{
				string key = AvailableNewLanguages.ElementAt(i).Key;
				if (key == CurrentLanguageCode)
				{
					idx = i;
					break;
				}
			}

			if (idx != -1)
			{
				comboboxLanguages.SelectedIndex = idx;
			}

			blockComboBox = false;
		}

		private static bool blockComboBox = false;

		/// <summary>Attempts to set the flag image for the selected language code</summary>
		/// <param name="flagFolder">The folder containing flag images</param>
		/// <param name="currentLanguageCodeArgument">The language code we wish to get the flag for</param>
		/// <param name="comboboxLanguages">A reference to the combobox used to select the UI language</param>
		/// <param name="languageImage">The path to the returned language image</param>
		/// <returns>True if we have found and successfully loaded the flag image</returns>
		public static bool SelectedLanguage(string flagFolder, ref string currentLanguageCodeArgument, ComboBox comboboxLanguages, out string languageImage)
		{
			languageImage = Path.CombineFile(flagFolder, "unknown.png");
			if (comboboxLanguages.SelectedIndex == -1)
			{
				return false;
			}
			KeyValuePair<string, string> kvp = (KeyValuePair<string, string>)comboboxLanguages.SelectedItem;
			if (!blockComboBox)
			{
				CurrentLanguageCode = kvp.Key;
				currentLanguageCodeArgument = kvp.Key;
			}

			try
			{
				languageImage = Path.CombineFile(flagFolder, AvailableNewLanguages[kvp.Key].Flag);
			}
			catch
			{
				// ignored
			}
			
			if (!File.Exists(languageImage)) 
			{
				languageImage = Path.CombineFile(flagFolder, "unknown.png");
			}
			return true;
        }

		/// <summary>Selects a language</summary>
		/// <param name="currentLanguageCodeArgument">The language code to select</param>
		/// <param name="comboboxLanguages">A reference to the combobox used to select the UI language</param>
		/// <returns>True if the language was found and selected successfully</returns>
        public static bool SelectedLanguage(ref string currentLanguageCodeArgument, ComboBox comboboxLanguages) {
			if (comboboxLanguages.SelectedIndex == -1)
			{
				return false;
			}
			KeyValuePair<string, string> kvp = (KeyValuePair<string, string>)comboboxLanguages.SelectedItem;
			if (!blockComboBox)
			{
				CurrentLanguageCode = kvp.Key;
				currentLanguageCodeArgument = kvp.Key;
			}
			
			return true;
		}

		internal static readonly Dictionary<string, NewLanguage> AvailableNewLanguages = new Dictionary<string, NewLanguage>();


	}
}
