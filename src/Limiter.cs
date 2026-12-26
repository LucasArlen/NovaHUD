using System;
using System.Collections.Generic;

namespace NovaHud
{
    // Diz o que está segurando o FPS, com uma amostra por segundo.
    public class Limiter
    {
        const int Keep = 5;
        readonly List<double> fps = new List<double>(), gpu = new List<double>();
        string last = "";

        public void Reset() { fps.Clear(); gpu.Clear(); last = ""; }

        public string Add(double f, double load, int hz, int cap = 0)
        {
            fps.Add(f); gpu.Add(load);
            if (fps.Count > Keep) { fps.RemoveAt(0); gpu.RemoveAt(0); }
            if (fps.Count < 3) return last;
            double g = Average(gpu), mean = Average(fps), min = double.MaxValue, max = 0;
            foreach (double v in fps) { min = Math.Min(min, v); max = Math.Max(max, v); }

            if (g >= 95) return last = "GPU";
            if (g > 90 && last != "") return last; // zona de dúvida: não fica trocando
            // Só um limite segura o FPS parado num número conhecido com a placa folgada.
            if (max - min <= mean * 0.015 && Known(mean, hz, cap)) return last = "limite de FPS";
            if (g <= 90) return last = "CPU ou jogo";
            return last;
        }

        static bool Known(double f, int hz, int cap)
        {
            List<double> caps = new List<double> { 24, 30, 40, 45, 60, 72, 75, 90, 100, 120, 141, 144, 160, 165, 180, 200, 240 };
            if (cap > 0) caps.Add(cap); // o limite escolhido no menu
            if (hz > 0)
            {
                caps.Add(hz); caps.Add(hz / 2.0); caps.Add(hz - 3);
                caps.Add(hz - hz * hz / 3600.0); // limite automático do Reflex com G-SYNC
            }
            foreach (double c in caps) if (Math.Abs(f - c) <= c * 0.007) return true;
            return false;
        }

        static double Average(List<double> v)
        {
            double s = 0;
            foreach (double x in v) s += x;
            return s / v.Count;
        }
    }
}
