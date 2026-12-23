using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RKOffline
{
// Minimal thread-independent JSON: objects are Dictionary<string,object>, arrays are List<object>
public sealed class Obj : Dictionary<string, object>
{
    public Obj Set(string k, object v)
    {
        this[k] = v;
        return this;
    }
    public string Str(string k)
    {
        object v;
        return TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
    }
    public long Num(string k)
    {
        object v;
        return TryGetValue(k, out v) && v != null && !(v is string) && !(v is bool)
                   ? Convert.ToInt64(v, CultureInfo.InvariantCulture)
                   : 0;
    }
    public bool Bool(string k)
    {
        object v;
        return TryGetValue(k, out v) && v is bool && (bool)v;
    }
    public Obj Sub(string k)
    {
        object v;
        Obj o = TryGetValue(k, out v) ? v as Obj : null;
        if (o == null)
        {
            o = new Obj();
            this[k] = o;
        }
        return o;
    }
    public List<object> Arr(string k)
    {
        object v;
        List<object> a = TryGetValue(k, out v) ? v as List<object> : null;
        if (a == null)
        {
            a = new List<object>();
            this[k] = a;
        }
        return a;
    }
}

public static class Json
{
    public static string Write(object v)
    {
        StringBuilder b = new StringBuilder();
        W(b, v);
        return b.ToString();
    }

    static void W(StringBuilder b, object v)
    {
        if (v == null)
        {
            b.Append("null");
            return;
        }
        if (v is string)
        {
            S(b, (string)v);
            return;
        }
        if (v is bool)
        {
            b.Append((bool)v ? "true" : "false");
            return;
        }
        IDictionary<string, object> d = v as IDictionary<string, object>;
        if (d != null)
        {
            b.Append('{');
            bool first = true;
            foreach (KeyValuePair<string, object> p in d)
            {
                if (!first)
                    b.Append(',');
                first = false;
                S(b, p.Key);
                b.Append(':');
                W(b, p.Value);
            }
            b.Append('}');
            return;
        }
        System.Collections.IEnumerable e = v as System.Collections.IEnumerable;
        if (e != null)
        {
            b.Append('[');
            bool first = true;
            foreach (object x in e)
            {
                if (!first)
                    b.Append(',');
                first = false;
                W(b, x);
            }
            b.Append(']');
            return;
        }
        b.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
    }

    static void S(StringBuilder b, string s)
    {
        b.Append('"');
        foreach (char c in s)
        {
            if (c == '"' || c == '\\')
                b.Append('\\').Append(c);
            else if (c == '\n')
                b.Append("\\n");
            else if (c == '\r')
                b.Append("\\r");
            else if (c == '\t')
                b.Append("\\t");
            else if (c < 32)
                b.Append("\\u").Append(((int)c).ToString("x4"));
            else
                b.Append(c);
        }
        b.Append('"');
    }

    public static object Read(string s)
    {
        int i = 0;
        object v = V(s, ref i);
        return v;
    }
    static void Ws(string s, ref int i)
    {
        while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '\ufeff'))
            i++;
    }

    static object V(string s, ref int i)
    {
        Ws(s, ref i);
        if (i >= s.Length)
            throw new FormatException("unexpected end of JSON");
        char c = s[i];
        if (c == '{')
        {
            Obj o = new Obj();
            i++;
            Ws(s, ref i);
            if (s[i] == '}')
            {
                i++;
                return o;
            }
            while (true)
            {
                Ws(s, ref i);
                string k = Q(s, ref i);
                Ws(s, ref i);
                if (s[i++] != ':')
                    throw new FormatException("expected ':' at " + i);
                o[k] = V(s, ref i);
                Ws(s, ref i);
                char n = s[i++];
                if (n == '}')
                    return o;
                if (n != ',')
                    throw new FormatException("expected ',' at " + i);
            }
        }
        if (c == '[')
        {
            List<object> a = new List<object>();
            i++;
            Ws(s, ref i);
            if (s[i] == ']')
            {
                i++;
                return a;
            }
            while (true)
            {
                a.Add(V(s, ref i));
                Ws(s, ref i);
                char n = s[i++];
                if (n == ']')
                    return a;
                if (n != ',')
                    throw new FormatException("expected ',' at " + i);
            }
        }
        if (c == '"')
            return Q(s, ref i);
        int st = i;
        while (i < s.Length && ",]}".IndexOf(s[i]) < 0 && !char.IsWhiteSpace(s[i]))
            i++;
        string t = s.Substring(st, i - st);
        if (t == "true")
            return true;
        if (t == "false")
            return false;
        if (t == "null")
            return null;
        long l;
        if (long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out l))
            return l;
        return double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    static string Q(string s, ref int i)
    {
        if (s[i] != '"')
            throw new FormatException("expected string at " + i);
        StringBuilder b = new StringBuilder();
        i++;
        while (s[i] != '"')
        {
            char c = s[i++];
            if (c != '\\')
            {
                b.Append(c);
                continue;
            }
            c = s[i++];
            switch (c)
            {
            case 'n':
                b.Append('\n');
                break;
            case 'r':
                b.Append('\r');
                break;
            case 't':
                b.Append('\t');
                break;
            case 'b':
                b.Append('\b');
                break;
            case 'f':
                b.Append('\f');
                break;
            case 'u':
                b.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber));
                i += 4;
                break;
            default:
                b.Append(c);
                break;
            }
        }
        i++;
        return b.ToString();
    }
}
}
