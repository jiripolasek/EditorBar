// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Worker;

internal sealed class SqlLexer(string source, OutlineFormat dialect)
{
    private string _delimiter = ";";

    public int Start { get; private set; }

    public int End { get; private set; }

    public string Token { get; private set; } = "";

    public bool IsName { get; private set; }

    public int IncompleteAt { get; private set; } = -1;

    public void Next()
    {
        this.IsName = false;
        this.SkipTrivia();
        this.Start = this.End;
        if (this.End >= source.Length)
        {
            this.Token = "";
            return;
        }

        if (this.Matches(this.End, this._delimiter))
        {
            this.End += this._delimiter.Length;
            this.Token = ";";
            return;
        }

        char c = source[this.End++];
        if (c is '\'' or '"' ||
            c == '[' && dialect is OutlineFormat.Sql or OutlineFormat.TransactSql or OutlineFormat.Sqlite ||
            c == '\u0060' && dialect is OutlineFormat.Sql or OutlineFormat.MySql or OutlineFormat.Sqlite)
        {
            this.ReadQuoted(c);
        }
        else if (c == '$' && dialect is OutlineFormat.Sql or OutlineFormat.PostgreSql && this.TryDollarQuote())
        {
            this.Token = "literal";
        }
        else if (char.IsLetter(c) || c is '_' or '@' or '#')
        {
            this.ReadWord();
        }
        else
        {
            this.Token = c is '(' or ')' or '.' or ',' ? c.ToString() : "symbol";
        }
    }

    private void ReadWord()
    {
        while (this.End < source.Length && (char.IsLetterOrDigit(source[this.End]) || source[this.End] is '_' or '$' or '#' or '@') &&
            !this.Matches(this.End, this._delimiter))
        {
            this.End++;
        }

        int length = this.End - this.Start;
        this.Token = length > 16 ? "identifier" : source.Substring(this.Start, length).ToUpperInvariant();
        this.IsName = true;

        if (this.Token == "GO" && dialect is OutlineFormat.TransactSql or OutlineFormat.Sql && this.StartsLine())
        {
            int p = this.SkipSpaces(this.End);
            while (p < source.Length && char.IsDigit(source[p]))
            {
                p++;
            }

            p = this.SkipSpaces(p);
            if (p == source.Length || source[p] is '\r' or '\n' || this.Matches(p, "--"))
            {
                this.End = p;
                this.Token = "batch";
                this.IsName = false;
            }
        }
        else if (this.Token == "DELIMITER" && dialect is OutlineFormat.MySql or OutlineFormat.Sql && this.StartsLine())
        {
            int start = this.SkipSpaces(this.End);
            this.End = start;
            while (this.End < source.Length && !char.IsWhiteSpace(source[this.End]))
            {
                this.End++;
            }

            if (this.End - start is > 0 and <= 32)
            {
                this._delimiter = source.Substring(start, this.End - start);
            }

            this.Token = "batch";
            this.IsName = false;
        }
    }

    private void SkipTrivia()
    {
        while (this.End < source.Length)
        {
            if (char.IsWhiteSpace(source[this.End]))
            {
                this.End++;
            }
            else if (this.Matches(this.End, "--") || source[this.End] == '#' && dialect == OutlineFormat.MySql)
            {
                while (this.End < source.Length && source[this.End] is not ('\r' or '\n'))
                {
                    this.End++;
                }
            }
            else if (this.Matches(this.End, "/*"))
            {
                int start = this.End;
                this.End += 2;
                int depth = 1;
                while (depth > 0 && this.End < source.Length)
                {
                    if (this.Matches(this.End, "*/"))
                    {
                        this.End += 2;
                        depth--;
                    }
                    else if (dialect is not (OutlineFormat.MySql or OutlineFormat.Sqlite) && this.Matches(this.End, "/*"))
                    {
                        this.End += 2;
                        depth++;
                    }
                    else
                    {
                        this.End++;
                    }
                }

                if (depth > 0)
                {
                    this.IncompleteAt = start;
                }
            }
            else
            {
                break;
            }
        }
    }

    private void ReadQuoted(char quote)
    {
        char close = quote == '[' ? ']' : quote;
        bool escapes = dialect == OutlineFormat.MySql ||
            quote == '\'' && this.Start > 0 && source[this.Start - 1] is 'e' or 'E' && dialect is OutlineFormat.Sql or OutlineFormat.PostgreSql;
        this.Token = quote == '\'' ? "literal" : "identifier";
        while (this.End < source.Length)
        {
            char c = source[this.End++];
            if (c == close)
            {
                if (this.End == source.Length || source[this.End] != close)
                {
                    this.IsName = quote != '\'';
                    return;
                }

                this.End++;
            }
            else if (escapes && c == '\\' && this.End < source.Length)
            {
                this.End++;
            }
        }

        this.IncompleteAt = this.Start;
    }

    private bool TryDollarQuote()
    {
        int p = this.End;
        while (p < source.Length && (source[p] == '_' || char.IsLetterOrDigit(source[p])))
        {
            p++;
        }

        if (p >= source.Length || source[p] != '$')
        {
            return false;
        }

        string tag = source.Substring(this.Start, p + 1 - this.Start);
        int close = source.IndexOf(tag, p + 1, StringComparison.Ordinal);
        if (close < 0)
        {
            this.IncompleteAt = this.Start;
            this.End = source.Length;
        }
        else
        {
            this.End = close + tag.Length;
        }

        return true;
    }

    private bool StartsLine()
    {
        int p = this.Start;
        while (p > 0 && source[p - 1] is ' ' or '\t')
        {
            p--;
        }

        return p == 0 || source[p - 1] is '\r' or '\n';
    }

    private int SkipSpaces(int position)
    {
        while (position < source.Length && source[position] is ' ' or '\t')
        {
            position++;
        }

        return position;
    }

    private bool Matches(int position, string value) =>
        source[position] == value[0] && position <= source.Length - value.Length &&
        string.CompareOrdinal(source, position, value, 0, value.Length) == 0;
}
