using System;
using System.Collections.Generic;
using OpenBveApi;
using OpenBveApi.Math;
using OpenBveApi.Interface;
using OpenBveApi.Routes;

// ReSharper disable NotAccessedVariable

namespace CsvRwRouteParser
{
	internal partial class Parser
	{
		/// <summary>Preprocesses the options contained within a route file</summary>
		/// <param name="Expressions">The initial list of expressions</param>
		/// <param name="Data">The finalized route data</param>
		/// <param name="UnitOfLength">The units of length conversion factor to be applied</param>
		/// <param name="PreviewOnly">Whether this is a preview only</param>
		private void PreprocessOptions(IList<Expression> Expressions, ref RouteData Data, ref double[] UnitOfLength, bool PreviewOnly)
		{
			string Section = "";
			bool SectionAlwaysPrefix = false;
			// process expressions
			for (int j = 0; j < Expressions.Count; j++)
			{
				if (Expressions[j].Skip)
				{
					continue;
				}
				if (Data.FileFormat == RoutefileFormat.RW && Expressions[j].Text.StartsWith("[") && Expressions[j].Text.EndsWith("]"))
				{
					Section = Expressions[j].Text.Substring(1, Expressions[j].Text.Length - 2).Trim();
					if (string.Compare(Section, "object", StringComparison.OrdinalIgnoreCase) == 0)
					{
						Section = "Structure";
					}
					else if (string.Compare(Section, "railway", StringComparison.OrdinalIgnoreCase) == 0)
					{
						Section = "Track";
					}
					SectionAlwaysPrefix = true;
				}
				else
				{
					Expressions[j].ConvertRwToCsv(Section, SectionAlwaysPrefix);
					// separate command and arguments
					Expressions[j].SeparateCommandsAndArguments(out string Command, out string ArgumentSequence, Culture, Data.FileFormat, true, Section);
					// process command
					bool NumberCheck = Data.FileFormat != RoutefileFormat.RW || string.Compare(Section, "track", StringComparison.OrdinalIgnoreCase) == 0;
					if (!NumberCheck || !NumberFormats.TryParseDoubleVb6(Command, UnitOfLength, out _))
					{
						// split arguments
						string[] Arguments;
						{
							int n = 0;
							for (int k = 0; k < ArgumentSequence.Length; k++)
							{
								if ((Data.FileFormat == RoutefileFormat.RW && ArgumentSequence[k] == ',') || ArgumentSequence[k] == ';')
								{
									n++;
								}
							}
							Arguments = new string[n + 1];
							int a = 0, h = 0;
							for (int k = 0; k < ArgumentSequence.Length; k++)
							{
								if ((Data.FileFormat == RoutefileFormat.RW && ArgumentSequence[k] == ',') || ArgumentSequence[k] == ';')
								{
									Arguments[h] = ArgumentSequence.Substring(a, k - a).Trim();
									a = k + 1; h++;
								}
							}
							if (ArgumentSequence.Length - a > 0)
							{
								Arguments[h] = ArgumentSequence.Substring(a).Trim();
								h++;
							}
							Array.Resize(ref Arguments, h);
						}
						// preprocess command
						if (string.Equals(Command, "with", StringComparison.OrdinalIgnoreCase))
						{
							SectionAlwaysPrefix = false;
							Section = Arguments.Length >= 1 ? Arguments[0] : string.Empty;
							Command = null;
						}
						else
						{
							if (Command.StartsWith("."))
							{
								Command = Section + Command;
							}
							else if (SectionAlwaysPrefix)
							{
								Command = Section + "." + Command;
							}
							Command = Command.Replace(".Void", string.Empty, StringComparison.InvariantCultureIgnoreCase);
						}
						// handle indices
						if (Command != null && Command.EndsWith(")"))
						{
							for (int k = Command.Length - 2; k >= 0; k--)
							{
								if (Command[k] == '(')
								{
									string Indices = Command.Substring(k + 1, Command.Length - k - 2).TrimStart();
									Command = Command.Substring(0, k).TrimEnd();
									int h = Indices.IndexOf(";", StringComparison.Ordinal);
									if (h >= 0)
									{
										string a = Indices.Substring(0, h).TrimEnd();
										string b = Indices.Substring(h + 1).TrimStart();
										if (a.Length > 0 && !NumberFormats.TryParseIntVb6(a, out _))
										{
											Command = null; break;
										}
										if (b.Length > 0 && !NumberFormats.TryParseIntVb6(b, out _))
										{
											Command = null;
										}
									}
									else
									{
										if (Indices.Length > 0 && !NumberFormats.TryParseIntVb6(Indices, out _))
										{
											Command = null;
										}
									}
									break;
								}
							}
						}
						// process command
						if (!string.IsNullOrEmpty(Command) && Command.Length > 8)
						{
							if(Enum.TryParse(Command.Substring(8), true, out OptionsCommand cmd))
								switch (cmd)
								{
									// options
									case OptionsCommand.UnitOfLength:
									{
										if (Arguments.Length == 0)
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "At least 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
										}
										else
										{
											UnitOfLength = new double[Arguments.Length];
											for (int i = 0; i < Arguments.Length; i++)
											{
												UnitOfLength[i] = i == Arguments.Length - 1 ? 1.0 : 0.0;
												if (Arguments[i].Length > 0 && !NumberFormats.TryParseDoubleVb6(Arguments[i], out UnitOfLength[i]))
												{
													Plugin.CurrentHost.AddMessage(MessageType.Error, false, "FactorInMeters" + i.ToString(Culture) + " is invalid in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
													UnitOfLength[i] = i == 0 ? 1.0 : 0.0;
												}
												else if (UnitOfLength[i] <= 0.0)
												{
													Plugin.CurrentHost.AddMessage(MessageType.Error, false, "FactorInMeters" + i.ToString(Culture) + " is expected to be positive in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
													UnitOfLength[i] = i == Arguments.Length - 1 ? 1.0 : 0.0;
												}
											}
										}
									}
										break;
									case OptionsCommand.UnitOfSpeed:
									{
										if (Arguments.Length < 1)
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
										}
										else
										{
											if (Arguments.Length > 1)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											}
											if (Arguments[0].Length > 0 && !NumberFormats.TryParseDoubleVb6(Arguments[0], out Data.UnitOfSpeed))
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "FactorInKmph is invalid in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												Data.UnitOfSpeed = 0.277777777777778;
											}
											else if (Data.UnitOfSpeed <= 0.0)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "FactorInKmph is expected to be positive in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												Data.UnitOfSpeed = 0.277777777777778;
											}
											else
											{
												Data.UnitOfSpeed *= 0.277777777777778;
											}
										}
									}
										break;
									case OptionsCommand.ObjectVisibility:
									{
										if (Arguments.Length == 0)
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
										}
										else
										{
											if (Arguments.Length > 1)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											}
											int mode = 0;
											if (Arguments.Length >= 1 && Arguments[0].Length != 0 && !NumberFormats.TryParseIntVb6(Arguments[0], out mode))
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Mode is invalid in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												mode = 0;
											}
											else if (mode < 0 || mode > 2)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The specified Mode is not supported in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												mode = 0;
											}
											Plugin.CurrentOptions.ObjectDisposalMode = (ObjectDisposalMode)mode;
										}
									}
										break;
									case OptionsCommand.CompatibleTransparencyMode:
									{
										//Whether to use fuzzy matching for BVE2 / BVE4 transparencies
										//Should be DISABLED on openBVE content
										if (PreviewOnly)
										{
											continue;
										}
										if (Arguments.Length == 0)
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
										}
										else
										{
											if (Arguments.Length > 1)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											}
											int mode = 0;
											if (Arguments.Length >= 1 && Arguments[0].Length != 0 && !NumberFormats.TryParseIntVb6(Arguments[0], out mode))
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Mode is invalid in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												mode = 0;
											}
											else if (mode != 0 && mode != 1)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The specified Mode is not supported in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												mode = 0;
											}
											Plugin.CurrentOptions.OldTransparencyMode = mode == 1;
										}
									}
										break;
									case OptionsCommand.EnableBveTsHacks:
									{
										//Whether to apply various hacks to fix BVE2 / BVE4 routes
										//Whilst this is harmless, it should be DISABLED on openBVE content
										//in order to ensure that all errors are correctly fixed by the developer
										if (PreviewOnly)
										{
											continue;
										}
										if (Arguments.Length == 0)
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
										}
										else
										{
											if (Arguments.Length > 1)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "Exactly 1 argument is expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											}
											int mode = 0;
											if (Arguments.Length >= 1 && Arguments[0].Length != 0 && !NumberFormats.TryParseIntVb6(Arguments[0], out mode))
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Mode is invalid in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												mode = 0;
											}
											else if (mode != 0 && mode != 1)
											{
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The specified Mode is not supported in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
												mode = 0;
											}
											Plugin.CurrentOptions.EnableBveTsHacks = mode == 1;
										}
									}
										break;
									case OptionsCommand.StartingDirection:
										if (Arguments.Length != 2)
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Exactly 2 arguments are expected in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											break;
										}

										if (!NumberFormats.TryParseDoubleVb6(Arguments[0], out Data.StartingDirection.X))
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "X is invalid in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											Data.StartingDirection.X = 0;
										}
										if (!NumberFormats.TryParseDoubleVb6(Arguments[1], out Data.StartingDirection.Y))
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Y is invalid in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											Data.StartingDirection.Y = 0;
										}

										if (Data.StartingDirection == Vector2.Null)
										{
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Direction must not be zero in " + Command + " at line " + Expressions[j].Line.ToString(Culture) + ", column " + Expressions[j].Column.ToString(Culture) + " in file " + Expressions[j].File);
											Data.StartingDirection = Vector2.Down;
										}
										break;
								}
						}
					}
				}
			}
		}
	}
}
