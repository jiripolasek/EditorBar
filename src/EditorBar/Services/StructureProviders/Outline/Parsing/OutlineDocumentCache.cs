// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed class OutlineDocumentCache
{
    private readonly Entry[] _entries = new Entry[OutlineProtocol.DocumentSlots];
    private byte _recent;

    public (byte Slot, string? Source) Lookup(object document, OutlineFormat format, bool isInitial)
    {
        if (this.Find(document) is { } slot)
        {
            var entry = this._entries[slot];
            return (slot, entry.Format == format ? entry.Source : null);
        }

        // Fill empty slots, then replace a preview before an edited document.
        byte older = (byte)(1 - this._recent);
        if (this._entries[this._recent].Document == null)
        {
            return (this._recent, null);
        }

        if (!this._entries[older].Edited)
        {
            return (older, null);
        }

        if (!this._entries[this._recent].Edited)
        {
            return (this._recent, null);
        }

        return (isInitial ? OutlineProtocol.Uncached : older, null);
    }

    public void Commit(byte slot, object document, OutlineFormat format, string source, bool isInitial)
    {
        if (slot != OutlineProtocol.Uncached)
        {
            this._entries[slot] = new Entry(document, format, source, !isInitial);
            this._recent = slot;
        }
    }

    public byte? Remove(object document)
    {
        var slot = this.Find(document);
        if (slot.HasValue)
        {
            this._entries[slot.Value] = default;
        }

        return slot;
    }

    private byte? Find(object document)
    {
        for (byte i = 0; i < this._entries.Length; i++)
        {
            if (ReferenceEquals(this._entries[i].Document, document))
            {
                return i;
            }
        }

        return null;
    }

    private readonly struct Entry(object document, OutlineFormat format, string source, bool edited)
    {
        public readonly object? Document = document;
        public readonly OutlineFormat Format = format;
        public readonly string? Source = source;
        public readonly bool Edited = edited;
    }
}
