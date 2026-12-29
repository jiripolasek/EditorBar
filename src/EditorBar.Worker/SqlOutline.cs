// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Worker;

internal sealed class SqlOutline(string source, OutlineFormat dialect, int? locatePosition = null)
{
    private readonly SqlLexer _lexer = new(source, dialect);
    private readonly List<OutlineRow> _rows = [];
    private int _truncatedAt = -1;

    public void Write(BinaryWriter output)
    {
        this._lexer.Next();
        while (this._truncatedAt < 0 && this._lexer.Token != "")
        {
            if (this._lexer.Token is "CREATE" or "ALTER")
            {
                this.ReadDeclaration();
            }
            else if (this.Take("WITH"))
            {
                this.ReadCommonTables();
            }
            else
            {
                this._lexer.Next();
            }
        }

        OutlineRow.Write(output, this._rows, this._truncatedAt >= 0 ? this._truncatedAt : this._lexer.IncompleteAt);
    }

    private void ReadDeclaration()
    {
        int start = this._lexer.Start;
        bool alter = this._lexer.Token == "ALTER";
        this._lexer.Next();
        bool batch = dialect == OutlineFormat.TransactSql;
        if (this.Take("OR"))
        {
            if (this.Take("ALTER"))
            {
                batch = true;
            }
            else if (!this.Take("REPLACE"))
            {
                return;
            }
        }

        while (this._lexer.Token is "TEMP" or "TEMPORARY" or "UNLOGGED" or "UNIQUE" or "CLUSTERED" or
            "NONCLUSTERED" or "MATERIALIZED" or "EXTERNAL" or "VIRTUAL")
        {
            this._lexer.Next();
        }

        OutlineKind? kind = this._lexer.Token switch
        {
            "TABLE" => OutlineKind.Table,
            "VIEW" => OutlineKind.View,
            "PROC" or "PROCEDURE" => OutlineKind.Procedure,
            "FUNCTION" => OutlineKind.Function,
            "INDEX" => OutlineKind.Index,
            "TRIGGER" => OutlineKind.Trigger,
            "SCHEMA" or "DATABASE" => OutlineKind.Namespace,
            "TYPE" => OutlineKind.TypeAlias,
            _ => null
        };
        if (kind == null)
        {
            return;
        }

        this._lexer.Next();
        if (kind == OutlineKind.Index)
        {
            this.Take("CONCURRENTLY");
        }

        if (this.Take("IF"))
        {
            this.Take("NOT");
            if (!this.Take("EXISTS"))
            {
                return;
            }
        }

        if (!this._lexer.IsName || this._lexer.Token is "AS" or "ON" or "CREATE" or "ALTER")
        {
            if (this._lexer.Token == "")
            {
                this._truncatedAt = start;
            }

            return;
        }

        int nameStart = this._lexer.Start;
        int nameEnd;
        do
        {
            nameEnd = this._lexer.End;
            this._lexer.Next();
        }
        while (this.Take(".") && this._lexer.IsName);

        int index = this._rows.Count;
        if (!this.Add(start, source.Length, nameStart, nameEnd, kind.Value))
        {
            return;
        }

        bool routine = kind is OutlineKind.Function or OutlineKind.Procedure;
        if (!alter && (routine || kind is OutlineKind.Table or OutlineKind.View) && this.Take("("))
        {
            this.ReadMembers(routine, parenthesized: true);
        }
        else if (kind == OutlineKind.Procedure && this._lexer.IsName && source[this._lexer.Start] == '@')
        {
            batch = true;
            this.ReadMembers(parameters: true, parenthesized: false);
        }

        if (this._truncatedAt < 0)
        {
            bool body = routine || kind == OutlineKind.Trigger;
            int end = this.ReadBody(body, batch && body);
            this.Close(index, end);
        }
    }

    private void ReadMembers(bool parameters, bool parenthesized)
    {
        while (this._lexer.Token is not ("" or "batch" or ";"))
        {
            if (parenthesized ? this.Take(")") : this._lexer.Token is "AS" or "WITH" or "FOR")
            {
                return;
            }

            int start = this._lexer.Start;
            if (parameters && this._lexer.Token is "IN" or "OUT" or "INOUT" or "VARIADIC")
            {
                this._lexer.Next();
            }

            int name = this._lexer.Start;
            int nameEnd = this._lexer.End;
            bool named = this._lexer.IsName && this._lexer.Token is not
                ("CONSTRAINT" or "PRIMARY" or "UNIQUE" or "FOREIGN" or "CHECK" or "KEY" or "INDEX" or "EXCLUDE");
            int depth = 0;
            int count = 0;
            while (this._lexer.Token is not ("" or "batch" or ";"))
            {
                if (depth == 0 && (this._lexer.Token is "," or ")" ||
                    !parenthesized && this._lexer.Token is "AS" or "WITH" or "FOR"))
                {
                    break;
                }

                if (!this.UpdateDepth(ref depth))
                {
                    return;
                }

                count++;
                this._lexer.Next();
            }

            // A single type in a PostgreSQL function signature has no parameter name.
            if (named && (!parameters || count > 1 || source[name] == '@') &&
                !this.Add(start, this._lexer.Start, name, nameEnd, parameters ? OutlineKind.Parameter : OutlineKind.Column))
            {
                return;
            }

            if (!this.Take(","))
            {
                break;
            }
        }

        if (parenthesized && !this.Take(")"))
        {
            this._truncatedAt = this._lexer.Start;
        }
    }

    private void ReadCommonTables()
    {
        this.Take("RECURSIVE");
        do
        {
            if (!this._lexer.IsName)
            {
                return;
            }

            int start = this._lexer.Start;
            int nameEnd = this._lexer.End;
            this._lexer.Next();
            if (this._lexer.Token == "(")
            {
                this.SkipGroup();
            }

            if (!this.Take("AS"))
            {
                return;
            }

            this.Take("NOT");
            this.Take("MATERIALIZED");
            if (this._lexer.Token != "(" || !this.Add(start, source.Length, start, nameEnd, OutlineKind.View))
            {
                return;
            }

            int index = this._rows.Count - 1;
            this.Close(index, this.SkipGroup());
        }
        while (this._truncatedAt < 0 && this.Take(","));
    }

    private int SkipGroup()
    {
        int depth = 0;
        int end;
        do
        {
            if (this._lexer.Token is "" or "batch" or ";" || !this.UpdateDepth(ref depth))
            {
                this._truncatedAt = this._lexer.Start;
                return this._lexer.Start;
            }

            end = this._lexer.End;
            this._lexer.Next();
        }
        while (depth > 0);

        return end;
    }

    private int ReadBody(bool routine, bool batch)
    {
        int depth = 0;
        int blocks = 0;
        while (this._truncatedAt < 0 && this._lexer.Token is not ("" or "batch"))
        {
            if (depth == 0 && this.Take("WITH"))
            {
                this.ReadCommonTables();
                continue;
            }

            if (!batch && depth == 0 && blocks == 0)
            {
                if (this._lexer.Token == ";")
                {
                    int end = this._lexer.End;
                    this._lexer.Next();
                    return end;
                }

                if (this._lexer.Token is "CREATE" or "ALTER")
                {
                    break;
                }
            }

            if (!this.UpdateDepth(ref depth))
            {
                return source.Length;
            }

            if (routine && !batch && depth == 0)
            {
                if (this._lexer.Token is "BEGIN" or "CASE")
                {
                    blocks++;
                }
                else if (blocks > 0 && this._lexer.Token == "END")
                {
                    blocks--;
                }
            }

            this._lexer.Next();
        }

        if (depth > 0 || blocks > 0)
        {
            this._truncatedAt = this._lexer.Start;
        }

        return this._lexer.Start;
    }

    private bool UpdateDepth(ref int depth)
    {
        if (this._lexer.Token == "(" && ++depth > (locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth))
        {
            this._truncatedAt = this._lexer.Start;
            return false;
        }

        if (this._lexer.Token == ")" && depth > 0)
        {
            depth--;
        }

        return true;
    }

    private bool Take(string token)
    {
        if (this._lexer.Token != token)
        {
            return false;
        }

        this._lexer.Next();
        return true;
    }

    private void Close(int index, int end)
    {
        var row = this._rows[index].WithEnd(end);
        if (row.IsNear(locatePosition))
        {
            this._rows[index] = row;
        }
        else
        {
            this._rows.RemoveRange(index, this._rows.Count - index);
        }
    }

    private bool Add(int start, int end, int nameStart, int nameEnd, OutlineKind kind)
    {
        var row = new OutlineRow(start, end, nameStart, nameEnd, kind);
        if (kind is OutlineKind.Column or OutlineKind.Parameter && !row.IsNear(locatePosition))
        {
            return true;
        }

        if (this._rows.Count == OutlineProtocol.MaxNodes)
        {
            this._truncatedAt = start;
            return false;
        }

        this._rows.Add(row);
        return true;
    }
}
