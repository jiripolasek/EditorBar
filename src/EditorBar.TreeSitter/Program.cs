// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Text;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Worker;

internal static class Program
{
    private static int Main()
    {
        using var input = new BinaryReader(Console.OpenStandardInput(), Encoding.Unicode);
        using var output = new BinaryWriter(new BufferedStream(Console.OpenStandardOutput()));
        var parsers = new DocumentParser?[OutlineProtocol.DocumentSlots];
        try
        {
            while (true)
            {
                byte tag = input.ReadByte();
                // .NET Framework can preface redirected stdin with the console encoding's BOM.
                if (tag == 0xEF && input.ReadByte() == 0xBB && input.ReadByte() == 0xBF)
                {
                    tag = input.ReadByte();
                }

                byte slot = input.ReadByte();
                if (slot >= parsers.Length && (slot != OutlineProtocol.Uncached || tag == OutlineProtocol.Release))
                {
                    throw new InvalidDataException();
                }

                if (tag == OutlineProtocol.Release)
                {
                    parsers[slot]?.Dispose();
                    parsers[slot] = null;
                    continue;
                }

                bool locate = tag == OutlineProtocol.Locate;
                var format = (OutlineFormat)(locate ? input.ReadByte() : tag);
                int? position = locate ? input.ReadInt32() : null;
                if (position is < 0 or > OutlineProtocol.MaxCharacters)
                {
                    throw new InvalidDataException();
                }

                if (locate && format.UsesTreeSitter())
                {
                    if (slot == OutlineProtocol.Uncached)
                    {
                        string text = input.ReadString();
                        if (text.Length > OutlineProtocol.MaxCharacters || position > text.Length)
                        {
                            throw new InvalidDataException();
                        }

                        using var preview = new DocumentParser(format);
                        preview.WriteLocation(output, position!.Value, text);
                    }
                    else if (parsers[slot] is { } cached && cached.Format == format)
                    {
                        cached.WriteLocation(output, position!.Value);
                    }
                    else
                    {
                        throw new InvalidDataException();
                    }

                    output.Flush();
                    continue;
                }

                int start = locate ? -1 : input.ReadInt32();
                int end = locate ? 0 : input.ReadInt32();
                string replacement = input.ReadString();
                if (!format.UsesTreeSitter())
                {
                    if (!format.UsesWorker() || slot != OutlineProtocol.Uncached || start != -1 || end != 0 ||
                        replacement.Length > OutlineProtocol.MaxCharacters || position > replacement.Length)
                    {
                        throw new InvalidDataException();
                    }

                    if (format == OutlineFormat.Yaml)
                    {
                        new YamlOutline(replacement, position).Write(output);
                    }
                    else if (format.IsSql())
                    {
                        new SqlOutline(replacement, format, position).Write(output);
                    }
                    else
                    {
                        PowerShellOutline.Write(replacement, format == OutlineFormat.PowerShellData, output, position);
                    }
                }
                else if (slot == OutlineProtocol.Uncached)
                {
                    using var preview = new DocumentParser(format);
                    preview.Update(start, end, replacement);
                    preview.WriteOutline(output);
                }
                else
                {
                    var parser = parsers[slot];
                    if (parser?.Format != format)
                    {
                        parser?.Dispose();
                        parsers[slot] = parser = new DocumentParser(format);
                    }

                    parser.Update(start, end, replacement);
                    parser.WriteOutline(output);
                }

                output.Flush();
            }
        }
        catch (EndOfStreamException)
        {
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetType().Name);
            return 1;
        }
        finally
        {
            foreach (var parser in parsers)
            {
                parser?.Dispose();
            }
        }
    }
}
