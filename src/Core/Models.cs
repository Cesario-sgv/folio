using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Folio.Core
{
    public enum Tool
    {
        Draw, Sketch, Outline, Write, Colour, Erase, Blend,
        Diagram, Fill, Cut, Photo, Text, Spotlight
    }

    public static class Tools
    {
        public static readonly Tool[] TrayOrder = { Tool.Draw, Tool.Sketch, Tool.Outline, Tool.Write, Tool.Colour, Tool.Erase, Tool.Blend, Tool.Diagram, Tool.Fill, Tool.Cut, Tool.Photo, Tool.Text, Tool.Spotlight };
        public static string Label(Tool t)
        {
            switch (t)
            {
                case Tool.Draw: return "Caneta";
                case Tool.Sketch: return "Lápis";
                case Tool.Outline: return "Marcador";
                case Tool.Write: return "Escrita";
                case Tool.Colour: return "Aguarela";
                case Tool.Erase: return "Borracha";
                case Tool.Blend: return "Esmagar";
                case Tool.Diagram: return "Diagrama";
                case Tool.Fill: return "Preencher";
                case Tool.Cut: return "Recortar";
                case Tool.Photo: return "Foto";
                case Tool.Text: return "Texto";
                case Tool.Spotlight: return "Destaque";
            }
            return t.ToString();
        }
        public static string ColorKey(Tool t)
        {
            switch (t)
            {
                case Tool.Draw: return "Draw";
                case Tool.Sketch: return "Sketch";
                case Tool.Outline: return "Outline";
                case Tool.Write: return "Write";
                case Tool.Colour: return "Colour";
                case Tool.Diagram: return "Diagram";
                case Tool.Fill: return "Fill";
                case Tool.Text: return "Text";
            }
            return null;
        }
        public static string Hint(Tool t)
        {
            switch (t)
            {
                case Tool.Draw: return "Caneta-tinteiro expressiva: mais rápido, mais grosso";
                case Tool.Sketch: return "Grafite com grão de papel fixo à página";
                case Tool.Outline: return "Marcador de feltro, traço constante";
                case Tool.Write: return "Caneta fina para caligrafia";
                case Tool.Colour: return "Aguarela macia que mistura pigmentos";
                case Tool.Erase: return "Borracha: apaga para transparência";
                case Tool.Blend: return "Esmaga e mistura a tinta com o dedo";
                case Tool.Diagram: return "Formas geométricas: desenha e arrasta para mover (Shift duplica)";
                case Tool.Fill: return "Toca para preencher uma forma, ou arrasta uma área livre";
                case Tool.Cut: return "Arrasta para recortar; move, duplica ou guarda em Clips";
                case Tool.Photo: return "Importa uma foto para a página";
                case Tool.Text: return "Toca para escrever; arrasta para mover; Shift+arrastar muda o estilo";
                case Tool.Spotlight: return "Arrasta uma área para destacar (o resto escurece)";
            }
            return "";
        }
    }

    public static class Covers
    {
        public static readonly string[] Names = { "terracotta", "ocean", "forest", "ochre", "plum", "charcoal", "teal", "rose", "indigo", "sand", "sky" };
        public static string ColorHex(string name)
        {
            switch (name)
            {
                case "terracotta": return "#C2543C";
                case "ocean": return "#2E6E8E";
                case "forest": return "#2E6B50";
                case "ochre": return "#C99A3C";
                case "plum": return "#6D4A7D";
                case "charcoal": return "#3A3B40";
                case "teal": return "#2F8F8B";
                case "rose": return "#B5636F";
                case "indigo": return "#3B4A8C";
                case "sand": return "#C2AA84";
                case "sky": return "#6FA3C8";
            }
            return "#C2543C";
        }
        public static string Label(string name)
        {
            switch (name)
            {
                case "terracotta": return "Terracota";
                case "ocean": return "Oceano";
                case "forest": return "Floresta";
                case "ochre": return "Ocre";
                case "plum": return "Ameixa";
                case "charcoal": return "Carvão";
                case "teal": return "Verde-água";
                case "rose": return "Rosa";
                case "indigo": return "Índigo";
                case "sand": return "Areia";
                case "sky": return "Céu";
                case "photo": return "A minha foto";
            }
            return name;
        }
    }

    public static class Templates
    {
        public static readonly string[] BuiltIn = { "blank", "ruled", "grid", "dots", "planner", "manuscript" };
        public static string Label(string id)
        {
            switch (id)
            {
                case "blank": return "Liso";
                case "ruled": return "Pautado";
                case "grid": return "Quadrícula";
                case "dots": return "Pontos";
                case "planner": return "Planificador";
                case "manuscript": return "Manuscrito";
            }
            if (!string.IsNullOrEmpty(id) && id.StartsWith("custom:")) return "Modelo personalizado";
            return id ?? "Liso";
        }
    }

    public class PageObject
    {
        public string id = Guid.NewGuid().ToString("N");
        public string type = "shape";       // "shape" | "text"
        public string shape = "";            // Line, Arc, Circle, Ellipse, Triangle, Rect, Diamond, Polygon, Star, Arrow
        public float[] pts;                  // shape vertices (flat x,y)
        public bool closed;
        public string color = "#2B2B2E";
        public float width = 3f;
        // text
        public float x, y, w = 420f;
        public string text = "";
        public string style = "Body";        // Title, Body, Bullet, Checkbox
        public bool done;

        public PageObject Clone()
        {
            return new PageObject
            {
                id = id, type = type, shape = shape, pts = pts == null ? null : (float[])pts.Clone(), closed = closed,
                color = color, width = width, x = x, y = y, w = w, text = text, style = style, done = done
            };
        }

        public List<Pt> GetPoints()
        {
            var list = new List<Pt>();
            if (pts == null) return list;
            for (int i = 0; i + 1 < pts.Length; i += 2) list.Add(new Pt(pts[i], pts[i + 1]));
            return list;
        }

        public void SetPoints(IEnumerable<Pt> points)
        {
            var l = new List<float>();
            foreach (var p in points) { l.Add(p.X); l.Add(p.Y); }
            pts = l.ToArray();
        }

        public string Describe()
        {
            if (type == "text")
            {
                string s = string.IsNullOrEmpty(text) ? "(texto vazio)" : (text.Length > 28 ? text.Substring(0, 28) + "…" : text);
                return "Texto: " + s;
            }
            return "Forma: " + shape;
        }
    }

    public class Page
    {
        public string id = Guid.NewGuid().ToString("N");
        public string template = "blank";
        public string background = "#FBF9F4";
        public List<PageObject> objects = new List<PageObject>();
        public string created = DateTime.Now.ToString("o");
        public string modified = DateTime.Now.ToString("o");

        [System.Text.Json.Serialization.JsonIgnore]
        public PageRuntime rt;

        public Page DeepClone(bool newIds = true)
        {
            var p = new Page
            {
                id = newIds ? Guid.NewGuid().ToString("N") : id,
                template = template, background = background, created = created, modified = modified,
                objects = objects.Select(o => { var c = o.Clone(); if (newIds) c.id = Guid.NewGuid().ToString("N"); return c; }).ToList()
            };
            if (rt != null && rt.Art != null)
            {
                // Copy raster pixels into the clone lazily via shared PNG snapshot
                p.rt = PageRuntime.CloneFrom(rt, p);
            }
            return p;
        }
    }

    public class Journal
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "Novo diário";
        public string cover = "terracotta";
        public string defaultTemplate = "blank";
        public string created = DateTime.Now.ToString("o");
        public string modified = DateTime.Now.ToString("o");
        public List<Page> pages = new List<Page>();
    }

    public class ClipItem
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "Clip";
        public string file = "";
        public string created = DateTime.Now.ToString("o");
    }

    public class Settings
    {
        public bool dark = false;
        public bool leftHanded = false;
        public bool reduceMotion = false;
        public bool sound = true;
        public bool exportWithBackground = true;
        public bool trayVisible = true;
        public string palette = "2B2B2E,6E7F8D,C8483B,E8883A,E5B93C,7FA36B,2F8F8B,3566B0,7A4E86";
        public Dictionary<string, string> toolColors = new Dictionary<string, string>();
        public string lastJournalId = "";
        public bool welcomeCreated = false;
        public float lastZoom = 1f;
    }

    public class LibraryData
    {
        public int version = 1;
        public string selectedJournalId = "";
        public List<Journal> journals = new List<Journal>();
        public List<ClipItem> clips = new List<ClipItem>();
        public Settings settings = new Settings();
    }

    public static class Json
    {
        private static readonly JsonSerializerOptions _options = new JsonSerializerOptions
        {
            MaxDepth = 100,
            IncludeFields = true
        };

        public static string Serialize(object o) => JsonSerializer.Serialize(o, _options);
        public static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, _options);
    }
}
