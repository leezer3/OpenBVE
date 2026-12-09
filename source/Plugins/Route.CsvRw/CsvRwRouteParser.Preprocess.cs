using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenBveApi;
using OpenBveApi.Interface;
using OpenBveApi.Math;

namespace CsvRwRouteParser
{
	internal partial class Parser
	{
		private void PreprocessSplitIntoExpressions(string FileName, List<string> Lines, out IList<Expression> Expressions, bool AllowRwRouteDescription, double trackPositionOffset = 0.0) {
			// use a high initial capacity to try and minimize churn
			Expressions = new List<Expression>(20000); 
			// RW comments
			if (Data.FileFormat == RoutefileFormat.RW) {
				for (int i = 0; i < Lines.Count; i++) {
					int Level = 0;
					for (int j = 0; j < Lines[i].Length; j++) {
						switch (Lines[i][j]) {
							case '(':
								Level++;
								break;
							case ')':
								Level--;
								break;
							case ';':
								if (Level == 0 || Plugin.CurrentOptions.EnableBveTsHacks)
								{
									Lines[i] = Lines[i].Substring(0, j).TrimEnd();
									j = Lines[i].Length;
								}
								break;
							case '=':
								if (Level == 0) {
									j = Lines[i].Length;
								}
								break;
						}
					}
				}
			}
			// parse
			for (int i = 0; i < Lines.Count; i++) {
				//Remove empty null characters
				//Found these in a couple of older routes, harmless but generate errors
				//Possibly caused by BVE-RR (DOS version)
				Lines[i] = Lines[i].Replace("\0", string.Empty);
				if (Data.FileFormat == RoutefileFormat.RW & AllowRwRouteDescription) {
					// ignore rw route description
					if (
						Lines[i].StartsWith("[", StringComparison.Ordinal) && Lines[i].IndexOf("]", StringComparison.Ordinal) > 0 ||
						Lines[i].StartsWith("$")
					) {
						AllowRwRouteDescription = false;
						CurrentRoute.Comment = CurrentRoute.Comment.Trim();
					} else {
						if (CurrentRoute.Comment.Length != 0) {
							CurrentRoute.Comment += "\n";
						}
						CurrentRoute.Comment += Lines[i];
						continue;
					}
				}
				{
					if (SplitLineHack)
					{
						// Count occurrences of ".Load" (case-insensitive)
						int loadCount = 0;
						int searchIndex = 0;
						string line = Lines[i];
						while (searchIndex < line.Length)
						{
							int pos = line.IndexOf(".Load", searchIndex, StringComparison.OrdinalIgnoreCase);
							if (pos == -1) break;
							loadCount++;
							searchIndex = pos + 5;
						}
						if (loadCount > 1)
						{
							string[] splitLine = Lines[i].Split(',');
							List<string> replacement = new List<string>(splitLine.Length);
							for (int j = splitLine.Length - 1; j >= 0; j--)
							{
								string newLine = splitLine[j].Trim();
								if (newLine.Length > 0)
								{
									replacement.Add(newLine);
								}
							}
							Lines.RemoveAt(i);
							Lines.InsertRange(i, replacement);
						}
					}
					// create expressions
					int Level = 0;
					int a = 0, c = 0;
					for (int j = 0; j < Lines[i].Length; j++) {
						switch (Lines[i][j]) {
							case '(':
								Level++;
								break;
							case ')':
								if (Plugin.CurrentOptions.EnableBveTsHacks)
								{

									if (Level > 0)
									{
										//Don't decrease the level below zero, as this messes up when extra closing brackets are encountered
										Level--;
									}
									else
									{
										Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "Invalid additional closing parenthesis encountered at line " + i + " character " + j + " in file " + FileName);
									}
								}
								else
								{
									Level--;
								}
								break;
							case ',':
								if (Level == 0 && Data.FileFormat != RoutefileFormat.RW) {
									string t = Lines[i].Substring(a, j - a).Trim();
									if (t.Length > 0 && !t.StartsWith(";"))
									{
										Expressions.Add(new Expression(FileName, t, i + 1, c + 1, trackPositionOffset));
									}
									a = j + 1;
									c++;
								}
								break;
							case '@':
								if (Data.FileFormat != RoutefileFormat.RW)
								{
									// @ is not a valid control character in CSV files
									break;
								}

								if (Plugin.CurrentOptions.EnableBveTsHacks)
								{
									if (Level != 0)
									{
										Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "Expression " + (Expressions.Count -1) + " was not closed correctly at line " + i + " character " + j + " in file " + FileName);
									}
									Level = 0;
								}
								
								if (Level == 0 && Data.FileFormat == RoutefileFormat.RW) {
									string t = Lines[i].Substring(a, j - a).Trim();
									if (t.Length > 0 && !t.StartsWith(";"))
									{
										Expressions.Add(new Expression(FileName, t, i + 1, c + 1, trackPositionOffset));
									}
									a = j + 1;
									c++;
								}
								break;
						}
					}
					if (Lines[i].Length - a > 0) {
						string t = Lines[i].Substring(a).Trim();
						if (t.Length > 0 && !t.StartsWith(";"))
						{
							Expressions.Add(new Expression(FileName, t, i + 1, c + 1, trackPositionOffset));
						}
					}
				}
			}
		}

		/// <summary>This function processes the list of expressions for $Char, $Rnd, $If and $Sub directives, and evaluates them into the final expressions dataset</summary>
		private void PreprocessChrRndSub(string FileName, System.Text.Encoding Encoding, ref IList<Expression> Expressions) {
			string[] Subs = new string[16];
			int openIfs = 0;
			for (int i = 0; i < Expressions.Count; i++) {
				if (Expressions[i].Skip)
				{
					continue;
				}
				string Epilog = " at line " + Expressions[i].Line.ToString(Culture) + ", column " + Expressions[i].Column.ToString(Culture) + " in file " + Expressions[i].File;
				bool continueWithNextExpression = false;
				for (int j = Expressions[i].Text.Length - 1; j >= 0; j--) {
					if (Expressions[i].Text[j] == '$') {
						int k;
						for (k = j + 1; k < Expressions[i].Text.Length; k++) {
							if (Expressions[i].Text[k] == '(') {
								break;
							}
							if (Expressions[i].Text[k] == '/' || Expressions[i].Text[k] == '\\') {
								k = Expressions[i].Text.Length + 1;
								break;
							}
						}
						if (k <= Expressions[i].Text.Length)
						{
							string t = Expressions[i].Text.Substring(j, k - j).TrimEnd();
							if (t[0] != '$' || !Enum.TryParse(t.Substring(1), true, out ControlCommands cmd))
							{
								break;
							}
							
							int l = 1, h;
							for (h = k + 1; h < Expressions[i].Text.Length; h++) {
								switch (Expressions[i].Text[h]) {
									case '(':
										l++;
										break;
									case ')':
										l--;
										if (l < 0) {
											continueWithNextExpression = true;
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Invalid parenthesis structure in " + t + Epilog);
										}
										break;
								}
								if (l <= 0) {
									break;
								}
							}
							if (continueWithNextExpression) {
								break;
							}
							if (l != 0) {
								Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Invalid parenthesis structure in " + t + Epilog);
								break;
							}
							string s = Expressions[i].Text.Substring(k + 1, h - k - 1).Trim();

							switch (cmd) {
								case ControlCommands.If:
								case ControlCommands.ElseIf:
									if (j != 0) {
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The $"+ cmd +" directive must not appear within another statement" + Epilog);
									} else
									{
										if (double.TryParse(s, NumberStyles.Float, Culture, out double num)) {
											openIfs++;
											Expressions[i].Text = string.Empty;
											if (num == 0.0) {
												/*
												 * Blank every expression until the matching $Else, $ElseIf or $EndIf
												 * */
												i++;
												int level = 1;
												while (i < Expressions.Count) {
													if (Expressions[i].Text.StartsWith("$if", StringComparison.OrdinalIgnoreCase))
													{
														Expressions[i].Skip = true;
														level++;
													} else if (Expressions[i].Text.StartsWith("$else", StringComparison.OrdinalIgnoreCase))
													{
														if (Expressions[i].Text.StartsWith("$elseif", StringComparison.OrdinalIgnoreCase))
														{
															i--;
															level--;
															break;
														}

														Expressions[i].Skip = true;
														if (level == 1) {
															level--;
															break;
														}
													} else if (Expressions[i].Text.StartsWith("$endif", StringComparison.OrdinalIgnoreCase)) {
														Expressions[i].Skip = true;
														level--;
														if (level == 0) {
															openIfs--;
															break;
														}
													} else {
														Expressions[i].Skip = true;
													}
													i++;
												}
												if (level != 0) {
													Plugin.CurrentHost.AddMessage(MessageType.Error, false, "$EndIf missing at the end of the file" + Epilog);
												}
											}
											continueWithNextExpression = true;
											break;
										}
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The $If condition does not evaluate to a number" + Epilog);
									}
									continueWithNextExpression = true;
									break;
								case ControlCommands.Else:
									/*
									 * Blank every expression until the matching $EndIf
									 * */
									Expressions[i].Skip = true;
									if (openIfs != 0) {
										i++;
										int level = 1;
										while (i < Expressions.Count) {
											if (Expressions[i].Text.StartsWith("$if", StringComparison.OrdinalIgnoreCase)) {
												Expressions[i].Skip = true;
												level++;
											} else if (Expressions[i].Text.StartsWith("$else", StringComparison.OrdinalIgnoreCase)) {
												Expressions[i].Skip = true;
												if (level == 1) {
													Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Duplicate $Else encountered" + Epilog);
												}
											} else if (Expressions[i].Text.StartsWith("$endif", StringComparison.OrdinalIgnoreCase)) {
												Expressions[i].Skip = true;
												level--;
												if (level == 0) {
													openIfs--;
													break;
												}
											} else {
												Expressions[i].Skip = true;
											}
											i++;
										}
										if (level != 0) {
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "$EndIf missing at the end of the file" + Epilog);
										}
									} else {
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "$Else without matching $If encountered" + Epilog);
									}
									continueWithNextExpression = true;
									break;
								case ControlCommands.EndIf:
									Expressions[i].Skip = true;
									if (openIfs != 0) {
										openIfs--;
									} else {
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "$EndIf without matching $If encountered" + Epilog);
									}
									continueWithNextExpression = true;
									break;
								case ControlCommands.Include:
									if (j != 0) {
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The $Include directive must not appear within another statement" + Epilog);
										continueWithNextExpression = true;
										break;
									}
									string[] args = s.Split(';');
									for (int ia = 0; ia < args.Length; ia++) {
										args[ia] = args[ia].Trim();
									}
									int count = (args.Length + 1) / 2;
									string[] files = new string[count];
									double[] weights = new double[count];
									double[] offsets = new double[count];
									double weightsTotal = 0.0;
									for (int ia = 0; ia < count; ia++) {
										string file;
										double offset;
										int colon = args[2 * ia].IndexOf(':');
										if (colon >= 0)
										{
											file = args[2 * ia].Substring(0, colon).TrimEnd();
											string value = args[2 * ia].Substring(colon + 1).TrimStart();
											if (!double.TryParse(value, NumberStyles.Float, Culture, out offset)) {
												continueWithNextExpression = true;
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The track position offset " + value + " is invalid in " + t + Epilog);
												break;
											}
										} else {
											file = args[2 * ia];
											offset = 0.0;
										}

										try
										{
											files[ia] = Path.CombineFile(Path.GetDirectoryName(FileName), file);
										}
										catch
										{
											continueWithNextExpression = true;
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The filename " + file + " contains invalid characters in " + t + Epilog);
											break;
										}
										
										offsets[ia] = offset;
										if (!System.IO.File.Exists(files[ia])) {
											continueWithNextExpression = true;
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "The file " + file + " could not be found in " + t + Epilog);
											break;
										}
										if (2 * ia + 1 < args.Length)
										{
											if (!NumberFormats.TryParseDoubleVb6(args[2 * ia + 1], out weights[ia])) {
												continueWithNextExpression = true;
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "A weight is invalid in " + t + Epilog);
												break;
											}
											if (weights[ia] <= 0.0) {
												continueWithNextExpression = true;
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "A weight is not positive in " + t + Epilog);
												break;
											}
											weightsTotal += weights[ia];
										}
										else {
											weights[ia] = 1.0;
											weightsTotal += 1.0;
										}
									}
									if (count == 0) {
										continueWithNextExpression = true;
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "No file was specified in " + t + Epilog);
										break;
									}
									if (!continueWithNextExpression) {
										double number = Plugin.CurrentHost.Random.NextDouble() * weightsTotal;
										double value = 0.0;
										int chosenIndex = 0;
										for (int ia = 0; ia < count; ia++) {
											value += weights[ia];
											if (value > number) {
												chosenIndex = ia;
												break;
											}
										}
										//Get the text encoding of our $Include file
										System.Text.Encoding includeEncoding = TextEncoding.GetSystemEncodingFromFile(files[chosenIndex]);
										if (!includeEncoding.Equals(Encoding) && includeEncoding.WindowsCodePage != Encoding.WindowsCodePage)
										{
											//If the encodings do not match, add a warning
											//This is not critical, but it's a bad idea to mix and match character encodings within a routefile, as the auto-detection may sometimes be wrong
											Plugin.CurrentHost.AddMessage(MessageType.Warning, false, "The text encoding of the $Include file " + files[chosenIndex] + " does not match that of the base routefile.");
										}
										List<string> lines = System.IO.File.ReadAllLines(files[chosenIndex], includeEncoding).ToList();
										PreprocessSplitIntoExpressions(files[chosenIndex], lines, out IList<Expression> expr, false, offsets[chosenIndex] + Expressions[i].TrackPositionOffset);
										Expressions[i].Skip = true; // always want to skip!
										if (expr.Count != 0) {
											// at this point, Expressions will always be List<T>
											((List<Expression>)Expressions).InsertRange(i, expr);
											i--;
										}
										continueWithNextExpression = true;
									}
									break;
								case ControlCommands.Chr:
									{
										if (NumberFormats.TryParseIntVb6(s, out int x)) {
											if (x < 0)
											{
												//Must be non-negative
												continueWithNextExpression = true;
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index must be a non-negative character in " + t + Epilog);
											}
											else
											{
												Expressions[i].Text = Expressions[i].Text.Substring(0, j) + char.ConvertFromUtf32(x) + Expressions[i].Text.Substring(h + 1);
											}
										}
										else {
											continueWithNextExpression = true;
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index is invalid in " + t + Epilog);
										}
									} break;
								case ControlCommands.ChrAscii:
								{
									if (NumberFormats.TryParseIntVb6(s, out int x))
									{
										if (x < 0 || x > 127)
										{
											//Standard ASCII characters from 0-127
											continueWithNextExpression = true;
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index does not correspond to a valid ASCII character in " + t + Epilog);
										}
										else
										{
											Expressions[i].Text = Expressions[i].Text.Substring(0, j) + char.ConvertFromUtf32(x) + Expressions[i].Text.Substring(h + 1);
										}
									}
									else
									{
										continueWithNextExpression = true;
										Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index is invalid in " + t + Epilog);
									}
								}
									break;
								case ControlCommands.Rnd:
									{
										int m = s.IndexOf(";", StringComparison.Ordinal);
										if (m >= 0)
										{
											string s1 = s.Substring(0, m).TrimEnd();
											string s2 = s.Substring(m + 1).TrimStart();
											if (NumberFormats.TryParseIntVb6(s1, out int x)) {
												if (NumberFormats.TryParseIntVb6(s2, out int y)) {
													int z = x + (int)Math.Floor(Plugin.CurrentHost.Random.NextDouble() * (y - x + 1));
													Expressions[i].Text = Expressions[i].Text.Substring(0, j) + z.ToString(Culture) + Expressions[i].Text.Substring(h + 1);
												} else {
													continueWithNextExpression = true;
													Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index2 is invalid in " + t + Epilog);
												}
											} else {
												continueWithNextExpression = true;
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index1 is invalid in " + t + Epilog);
											}
										} else {
											continueWithNextExpression = true;
											if (NumberFormats.TryParseIntVb6(s, out int r))
											{
												// only one number- return this as the result
												Expressions[i].Text = Expressions[i].Text.Substring(0, j) + r.ToString(Culture) + Expressions[i].Text.Substring(h + 1);
												continueWithNextExpression = false;
											}
											Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Two arguments are expected in " + t + Epilog);
										}
									} break;
								case ControlCommands.Sub:
									{
										l = 0;
										bool f = false;
										int m;
										for (m = h + 1; m < Expressions[i].Text.Length; m++) {
											switch (Expressions[i].Text[m]) {
													case '(': l++; break;
													case ')': l--; break;
													case '=':
														if (l == 0)
														{
															f = true;
														}
														break;
												default:
													if (!char.IsWhiteSpace(Expressions[i].Text[m])) l = -1;
													break;
											}
											if (f | l < 0) break;
										}
										if (f) {
											l = 0;
											int n;
											for (n = m + 1; n < Expressions[i].Text.Length; n++) {
												switch (Expressions[i].Text[n]) {
														case '(': l++; break;
														case ')': l--; break;
												}
												if (l < 0) break;
											}
											if (NumberFormats.TryParseIntVb6(s, out int x)) {
												if (x >= 0) {
													while (x >= Subs.Length) {
														Array.Resize(ref Subs, Subs.Length << 1);
													}
													Subs[x] = Expressions[i].Text.Substring(m + 1, n - m - 1).Trim();
													Expressions[i].Text = Expressions[i].Text.Substring(0, j) + Expressions[i].Text.Substring(n);
												} else {
													continueWithNextExpression = true;
													Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index is expected to be non-negative in " + t + Epilog);
												}
											} else {
												continueWithNextExpression = true;
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index is invalid in " + t + Epilog);
											}
										} else {
											if (NumberFormats.TryParseIntVb6(s, out int x)) {
												if (Plugin.CurrentOptions.EnableBveTsHacks && EnabledHacks.AllowArgumentsAfterClosingBracket)
													if (j > 1 && Expressions[i].Text[j - 1] == ')' && Expressions[i].Text[j - 2] == ';')
													{
														// consume incorrect closing bracket
														j--;
													}


												if (x >= 0 && x < Subs.Length && Subs[x] != null) {
													Expressions[i].Text = Expressions[i].Text.Substring(0, j) + Subs[x] + Expressions[i].Text.Substring(h + 1);
												} else {
													continueWithNextExpression = true;
													Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index is out of range in " + t + Epilog);
													Expressions[i].Text = Expressions[i].Text.Substring(0, j) + Expressions[i].Text.Substring(h + 1);
												}
											} else {
												continueWithNextExpression = true;
												Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Index is invalid in " + t + Epilog);
												Expressions[i].Text = Expressions[i].Text.Substring(0, j) + Expressions[i].Text.Substring(h + 1);
											}
										}
										
									}
									break;
							}
						}
					}
					if (continueWithNextExpression) {
						break;
					}
				}
			}
			// handle comments introduced via chr, rnd, sub
			for (int i = 0; i < Expressions.Count; i++)
			{
				Expressions[i].Text = Expressions[i].Text.Trim();
				if (Expressions[i].Text.Length != 0 && Expressions[i].Text[0] == ';')
				{
					Expressions[i].Skip = true;
				}
			}
		}

		private void PreprocessSortByTrackPosition(double[] unitFactors, ref IList<Expression> Expressions) {
			List<KeyValuePair<double, Expression>> positionedExpressions = new List<KeyValuePair<double, Expression>>(Expressions.Count);
			double a = -1.0, pa = -1.0;
			bool numberCheck = Data.FileFormat != RoutefileFormat.RW;
			for (int i = 0; i < Expressions.Count; i++) {
				if (Expressions[i].Skip)
				{
					continue;
				}
				if (Data.FileFormat == RoutefileFormat.RW) {
					// only check for track positions in the railway section for RW routes
					if (Expressions[i].Text.StartsWith("[", StringComparison.Ordinal) && Expressions[i].Text.EndsWith("]", StringComparison.Ordinal))
					{
						string s = Expressions[i].Text.Substring(1, Expressions[i].Text.Length - 2).Trim();
						numberCheck = string.Compare(s, "Railway", StringComparison.OrdinalIgnoreCase) == 0;
					}
				}
				if (numberCheck && NumberFormats.TryParseDouble(Expressions[i].Text, unitFactors, out double x)) {
					x += Expressions[i].TrackPositionOffset;
					if (x >= 0.0) {
						if (Plugin.CurrentOptions.EnableBveTsHacks)
						{
							switch (System.IO.Path.GetFileName(Expressions[i].File.ToLowerInvariant()))
							{
								case "balloch - dumbarton central special nighttime run.csv":
								case "balloch - dumbarton central summer 2004 morning run.csv":
									if (x != 0 || a != 4125)
									{
										//Misplaced comma in the middle of the line causes this to be interpreted as a track position
										a = x;
									}
									break;
								default:
									a = x;
									break;
							}
						}
						else
						{
							a = x;
						}
						
					} else {
						Plugin.CurrentHost.AddMessage(MessageType.Error, false, "Negative track position encountered at line " + Expressions[i].Line.ToString(Culture) + ", column " + Expressions[i].Column.ToString(Culture) + " in file " + Expressions[i].File);
					}
				} else {
					if (pa != a)
					{
						positionedExpressions.Add(new KeyValuePair<double, Expression>(a, new Expression(string.Empty, (a / unitFactors[unitFactors.Length - 1]).ToString(Culture), -1, -1, -1)));
						pa = a;
					}
					positionedExpressions.Add(new KeyValuePair<double, Expression>(a, Expressions[i]));
				}
			}
			Expressions = positionedExpressions.OrderBy(p => p.Key).Select(p => p.Value).ToList();
		}
	}
}
