using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AnimeshitEquipManager.Localization
{
	/// <summary>
	/// Minimal JSON reader for the language files. Newtonsoft.Json is shipped as an IL2CPP
	/// interop assembly and its generic JsonConvert.DeserializeObject&lt;T&gt; cannot be used
	/// with plugin-defined managed types (the generic method store throws on first use), so
	/// the language bundles are parsed by this self-contained reader instead: no external
	/// dependency and no il2cpp generic call.
	/// </summary>
	internal static class MiniJson
	{
		internal static Dictionary<string, object> ParseObject(string json)
		{
			if (json == null) throw new FormatException("JSON input is null");

			var parser = new Parser(json);
			parser.SkipWhitespace();
			object value = parser.ParseValue();
			parser.SkipWhitespace();
			if (!parser.AtEnd) throw parser.Error("unexpected trailing content");

			var obj = value as Dictionary<string, object>;
			if (obj == null) throw parser.Error("root is not a JSON object");
			return obj;
		}

		/// <summary>Parses any root value (object, array, string, ...); arrays become List&lt;object&gt;.</summary>
		internal static object ParseValue(string json)
		{
			if (json == null) throw new FormatException("JSON input is null");

			var parser = new Parser(json);
			parser.SkipWhitespace();
			object value = parser.ParseValue();
			parser.SkipWhitespace();
			if (!parser.AtEnd) throw parser.Error("unexpected trailing content");
			return value;
		}

		private sealed class Parser
		{
			private readonly string _text;
			private int _pos;

			internal Parser(string text)
			{
				_text = text;
				_pos = 0;
				// Skip a UTF-8 BOM when it survived decoding.
				if (_text.Length > 0 && _text[0] == '\uFEFF') _pos = 1;
			}

			internal bool AtEnd
			{
				get { return _pos >= _text.Length; }
			}

			internal FormatException Error(string message)
			{
				return new FormatException(message + " at position " + _pos);
			}

			internal void SkipWhitespace()
			{
				while (_pos < _text.Length)
				{
					char c = _text[_pos];
					if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { _pos++; continue; }
					break;
				}
			}

			internal object ParseValue()
			{
				SkipWhitespace();
				if (AtEnd) throw Error("unexpected end of input");

				char c = _text[_pos];
				switch (c)
				{
					case '{': return ParseObjectValue();
					case '[': return ParseArray();
					case '"': return ParseString();
					case 't': ExpectLiteral("true"); return true;
					case 'f': ExpectLiteral("false"); return false;
					case 'n': ExpectLiteral("null"); return null;
					default:
						if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
						throw Error("unexpected character '" + c + "'");
				}
			}

			private Dictionary<string, object> ParseObjectValue()
			{
				var map = new Dictionary<string, object>(StringComparer.Ordinal);
				_pos++; // '{'
				SkipWhitespace();
				if (!AtEnd && _text[_pos] == '}')
				{
					_pos++;
					return map;
				}

				while (true)
				{
					SkipWhitespace();
					if (AtEnd || _text[_pos] != '"') throw Error("expected object key");
					string key = ParseString();
					SkipWhitespace();
					if (AtEnd || _text[_pos] != ':') throw Error("expected ':' after object key");
					_pos++;
					map[key] = ParseValue();
					SkipWhitespace();
					if (AtEnd) throw Error("unterminated object");
					char c = _text[_pos];
					if (c == ',') { _pos++; continue; }
					if (c == '}') { _pos++; return map; }
					throw Error("expected ',' or '}' in object");
				}
			}

			private List<object> ParseArray()
			{
				var list = new List<object>();
				_pos++; // '['
				SkipWhitespace();
				if (!AtEnd && _text[_pos] == ']')
				{
					_pos++;
					return list;
				}

				while (true)
				{
					list.Add(ParseValue());
					SkipWhitespace();
					if (AtEnd) throw Error("unterminated array");
					char c = _text[_pos];
					if (c == ',') { _pos++; continue; }
					if (c == ']') { _pos++; return list; }
					throw Error("expected ',' or ']' in array");
				}
			}

			private string ParseString()
			{
				_pos++; // opening quote
				var sb = new StringBuilder();
				while (true)
				{
					if (AtEnd) throw Error("unterminated string");
					char c = _text[_pos++];
					if (c == '"') return sb.ToString();
					if (c != '\\')
					{
						sb.Append(c);
						continue;
					}

					if (AtEnd) throw Error("unterminated escape");
					char e = _text[_pos++];
					switch (e)
					{
						case '"': sb.Append('"'); break;
						case '\\': sb.Append('\\'); break;
						case '/': sb.Append('/'); break;
						case 'b': sb.Append('\b'); break;
						case 'f': sb.Append('\f'); break;
						case 'n': sb.Append('\n'); break;
						case 'r': sb.Append('\r'); break;
						case 't': sb.Append('\t'); break;
						case 'u':
							if (_pos + 4 > _text.Length) throw Error("truncated \\u escape");
							string hex = _text.Substring(_pos, 4);
							int code;
							if (!int.TryParse(hex, NumberStyles.HexNumber,
								CultureInfo.InvariantCulture, out code))
							{
								throw Error("invalid \\u escape '" + hex + "'");
							}
							sb.Append((char)code);
							_pos += 4;
							break;
						default:
							throw Error("invalid escape '\\" + e + "'");
					}
				}
			}

			private object ParseNumber()
			{
				int start = _pos;
				if (_text[_pos] == '-') _pos++;
				while (_pos < _text.Length && char.IsDigit(_text[_pos])) _pos++;
				if (_pos < _text.Length && _text[_pos] == '.')
				{
					_pos++;
					while (_pos < _text.Length && char.IsDigit(_text[_pos])) _pos++;
				}
				if (_pos < _text.Length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
				{
					_pos++;
					if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-')) _pos++;
					while (_pos < _text.Length && char.IsDigit(_text[_pos])) _pos++;
				}

				string raw = _text.Substring(start, _pos - start);
				double value;
				if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
				{
					throw Error("invalid number '" + raw + "'");
				}
				return value;
			}

			private void ExpectLiteral(string literal)
			{
				if (_pos + literal.Length > _text.Length ||
					string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
				{
					throw Error("expected '" + literal + "'");
				}
				_pos += literal.Length;
			}
		}
	}
}
