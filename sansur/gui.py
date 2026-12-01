"""Pencereli arayüz (tkinter)."""
from __future__ import annotations

import os
import queue
import threading
import tkinter as tk
from dataclasses import asdict
from tkinter import messagebox, ttk

from .config import Config, load_config, save_config
from .model import MODEL_NAME, base_dir, download_model
from .words import WordList, load_model_vocab

DEFAULT_LABEL = "(Windows varsayılanı)"

WORDS_TEMPLATE = """# Her satıra bir kelime yazın. # ile başlayan satırlar yok sayılır.
#   kelime    -> yalnızca bu kelime
#   kelime*   -> bu kökle başlayan her şey (kelimeler, kelimeyi, ...)
"""


class MainWindow:
    def __init__(self, root: tk.Tk):
        self.root = root
        self.base = base_dir()
        os.chdir(self.base)
        self.cfg_path = os.path.join(self.base, "config.json")
        self.cfg = load_config(self.cfg_path)
        self.cfg.model_path = os.path.join("models", MODEL_NAME)
        if not os.path.exists(self.cfg.words_file):
            with open(self.cfg.words_file, "w", encoding="utf-8") as f:
                f.write(WORDS_TEMPLATE)
        self.app = None
        self.logq: queue.Queue[str] = queue.Queue()
        # Arka plan iş parçacıklarından arayüze yapılacak çağrılar (tkinter yalnızca ana iş parçacığında)
        self.uiq: queue.Queue = queue.Queue()

        root.title("Yayın Sansürü")
        root.geometry("760x640")
        root.minsize(640, 520)
        self._build()
        self._load_devices()
        self._load_words()
        self._update_model_state()
        root.protocol("WM_DELETE_WINDOW", self._on_close)
        root.after(100, self._poll)

    # ---------------------------------------------------------------- arayüz
    def _build(self) -> None:
        pad = {"padx": 8, "pady": 4}
        top = ttk.Frame(self.root)
        top.pack(fill="x", **pad)
        self.start_btn = ttk.Button(top, text="▶ Başlat", command=self._toggle, width=14)
        self.start_btn.pack(side="left")
        self.status = ttk.Label(top, text="Durdu", foreground="gray")
        self.status.pack(side="left", padx=10)
        self.level = ttk.Progressbar(top, length=160, maximum=1.0)
        self.level.pack(side="right")
        ttk.Label(top, text="Mikrofon:").pack(side="right")

        nb = ttk.Notebook(self.root)
        nb.pack(fill="both", expand=True, **pad)
        nb.add(self._settings_tab(nb), text="Ayarlar")
        nb.add(self._words_tab(nb), text="Yasaklı Kelimeler")
        nb.add(self._log_tab(nb), text="Kayıt")
        self.nb = nb

    def _settings_tab(self, parent) -> ttk.Frame:
        f = ttk.Frame(parent, padding=10)
        f.columnconfigure(1, weight=1)
        r = 0

        def pct(var):
            """Kaydırma çubuğunun yanında yüzde göster."""
            lbl = ttk.Label(f, width=5)
            upd = lambda *_: lbl.configure(text=f"%{round(var.get() * 100)}")
            var.trace_add("write", upd)
            upd()
            return lbl

        def row(label, widget, hint=""):
            nonlocal r
            ttk.Label(f, text=label).grid(row=r, column=0, sticky="w", pady=4)
            widget.grid(row=r, column=1, sticky="ew", pady=4)
            if isinstance(hint, ttk.Label):
                hint.grid(row=r, column=2, sticky="w", padx=6)
            elif hint:
                ttk.Label(f, text=hint, foreground="gray").grid(row=r, column=2, sticky="w", padx=6)
            r += 1

        self.v_mic = tk.StringVar()
        self.v_game = tk.StringVar()
        self.v_out = tk.StringVar()
        self.cb_mic = ttk.Combobox(f, textvariable=self.v_mic, state="readonly")
        self.cb_game = ttk.Combobox(f, textvariable=self.v_game, state="readonly")
        self.cb_out = ttk.Combobox(f, textvariable=self.v_out, state="readonly")
        row("Mikrofon", self.cb_mic)
        row("Oyun sesi (kulaklık)", self.cb_game, "oyunu duyduğunuz cihaz")
        row("Çıkış", self.cb_out, "CABLE Input olmalı")
        ttk.Button(f, text="Cihazları yenile", command=self._load_devices).grid(
            row=r, column=1, sticky="w"); r += 1

        ttk.Separator(f).grid(row=r, column=0, columnspan=3, sticky="ew", pady=8); r += 1

        self.v_delay = tk.IntVar(value=self.cfg.delay_ms)
        row("Gecikme (ms)", ttk.Spinbox(f, from_=500, to=5000, increment=100,
                                        textvariable=self.v_delay, width=8),
            "OBS'teki görüntü gecikmesiyle AYNI olmalı")
        self.v_game_on = tk.BooleanVar(value=self.cfg.game_audio)
        row("", ttk.Checkbutton(f, text="Oyun sesini de geciktirip yayına ver",
                                variable=self.v_game_on))
        self.v_mic_vol = tk.DoubleVar(value=self.cfg.mic_volume)
        row("Mikrofon seviyesi", ttk.Scale(f, from_=0, to=2, variable=self.v_mic_vol), pct(self.v_mic_vol))
        self.v_game_vol = tk.DoubleVar(value=self.cfg.game_volume)
        row("Oyun sesi seviyesi", ttk.Scale(f, from_=0, to=2, variable=self.v_game_vol), pct(self.v_game_vol))

        ttk.Separator(f).grid(row=r, column=0, columnspan=3, sticky="ew", pady=8); r += 1

        self.v_beep_hz = tk.IntVar(value=int(self.cfg.beep_hz))
        row("Bip tonu (Hz)", ttk.Spinbox(f, from_=200, to=4000, increment=100,
                                         textvariable=self.v_beep_hz, width=8))
        self.v_beep_vol = tk.DoubleVar(value=self.cfg.beep_volume)
        row("Bip seviyesi", ttk.Scale(f, from_=0, to=1, variable=self.v_beep_vol), pct(self.v_beep_vol))
        self.v_pad = tk.IntVar(value=int(self.cfg.pad_ms))
        row("Bip payı (ms)", ttk.Spinbox(f, from_=0, to=500, increment=20,
                                         textvariable=self.v_pad, width=8),
            "kelimenin önüne/arkasına eklenir")
        self.v_grammar = tk.BooleanVar(value=self.cfg.grammar_mode)
        row("", ttk.Checkbutton(f, text="Yalnızca listedeki kelimeleri ara (önerilen)",
                                variable=self.v_grammar))

        ttk.Separator(f).grid(row=r, column=0, columnspan=3, sticky="ew", pady=8); r += 1
        mf = ttk.Frame(f)
        mf.grid(row=r, column=0, columnspan=3, sticky="ew"); r += 1
        self.model_lbl = ttk.Label(mf, text="")
        self.model_lbl.pack(side="left")
        self.model_btn = ttk.Button(mf, text="Modeli indir (~35 MB)", command=self._download_model)
        self.model_btn.pack(side="right")
        self.model_bar = ttk.Progressbar(mf, length=150, maximum=1.0)

        ttk.Button(f, text="Ayarları kaydet", command=self._save_settings).grid(
            row=r, column=0, sticky="w", pady=10)
        return f

    def _words_tab(self, parent) -> ttk.Frame:
        f = ttk.Frame(parent, padding=10)
        ttk.Label(f, text="Her satıra bir kelime. Ekli halleri de yakalamak için kökün sonuna * koyun (ör. kelime*).",
                  wraplength=680).pack(anchor="w")
        self.words_txt = tk.Text(f, wrap="none", height=15, undo=True, font=("Consolas", 11))
        self.words_txt.pack(fill="both", expand=True, pady=6)
        bf = ttk.Frame(f)
        bf.pack(fill="x")
        ttk.Button(bf, text="Kaydet", command=self._save_words).pack(side="left")
        ttk.Button(bf, text="Model sözlüğünde kontrol et", command=self._check_words).pack(side="left", padx=6)
        self.words_info = ttk.Label(bf, text="", foreground="gray")
        self.words_info.pack(side="left", padx=6)
        return f

    def _log_tab(self, parent) -> ttk.Frame:
        f = ttk.Frame(parent, padding=10)
        self.log_txt = tk.Text(f, wrap="word", state="disabled", font=("Consolas", 10))
        sb = ttk.Scrollbar(f, command=self.log_txt.yview)
        self.log_txt.configure(yscrollcommand=sb.set)
        sb.pack(side="right", fill="y")
        self.log_txt.pack(fill="both", expand=True)
        self.log_txt.tag_configure("bip", foreground="#c0392b")
        self.log_txt.tag_configure("warn", foreground="#d35400")
        return f

    # ---------------------------------------------------------------- veri
    def _load_devices(self) -> None:
        try:
            from .app import device_names
            mics, spks = device_names()
        except Exception as e:
            self.log(f"Cihazlar okunamadı: {e}")
            mics, spks = [], []
        self.cb_mic["values"] = [DEFAULT_LABEL] + mics
        self.cb_game["values"] = [DEFAULT_LABEL] + spks
        self.cb_out["values"] = spks

        def pick(var, values, wanted, default):
            match = next((v for v in values if wanted and wanted.lower() in v.lower()), None)
            var.set(match or default)

        pick(self.v_mic, mics, self.cfg.mic_device, DEFAULT_LABEL)
        pick(self.v_game, spks, self.cfg.game_device, DEFAULT_LABEL)
        cable = next((s for s in spks if "cable input" in s.lower()), spks[0] if spks else "")
        pick(self.v_out, spks, self.cfg.output_device, cable)
        if not any("cable" in s.lower() for s in spks):
            self.log("UYARI: VB-Audio Virtual Cable bulunamadı. vb-audio.com/Cable adresinden kurun.")

    def _collect(self) -> Config:
        def dev(v):
            return "" if v == DEFAULT_LABEL else v
        cfg = Config(**asdict(self.cfg))
        cfg.mic_device = dev(self.v_mic.get())
        cfg.game_device = dev(self.v_game.get())
        cfg.output_device = self.v_out.get()
        cfg.delay_ms = int(self.v_delay.get())
        cfg.game_audio = bool(self.v_game_on.get())
        cfg.mic_volume = round(float(self.v_mic_vol.get()), 2)
        cfg.game_volume = round(float(self.v_game_vol.get()), 2)
        cfg.beep_hz = int(self.v_beep_hz.get())
        cfg.beep_volume = round(float(self.v_beep_vol.get()), 2)
        cfg.pad_ms = int(self.v_pad.get())
        cfg.grammar_mode = bool(self.v_grammar.get())
        return cfg

    def _save_settings(self) -> bool:
        try:
            self.cfg = self._collect()
        except (tk.TclError, ValueError):
            messagebox.showerror("Hata", "Sayısal alanlara geçerli bir sayı girin.")
            return False
        save_config(self.cfg, self.cfg_path)
        self.status.configure(text="Ayarlar kaydedildi", foreground="gray")
        return True

    def _load_words(self) -> None:
        with open(self.cfg.words_file, encoding="utf-8-sig") as f:
            self.words_txt.delete("1.0", "end")
            self.words_txt.insert("1.0", f.read())
        self._count_words()

    def _save_words(self) -> None:
        with open(self.cfg.words_file, "w", encoding="utf-8") as f:
            f.write(self.words_txt.get("1.0", "end-1c"))
        self._count_words()
        if self.app:
            self.words_info.configure(text="Kaydedildi. Etkin olması için Durdur → Başlat yapın.")

    def _count_words(self) -> None:
        n = len(WordList(self.words_txt.get("1.0", "end-1c").splitlines()))
        self.words_info.configure(text=f"{n} kayıt")

    def _check_words(self) -> None:
        self._save_words()
        vocab = load_model_vocab(self.cfg.model_path)
        if vocab is None:
            messagebox.showinfo("Kontrol", "Önce Ayarlar sekmesinden modeli indirin.")
            return
        words, missing = WordList.from_file(self.cfg.words_file).grammar(vocab)
        msg = f"Aranacak kelime biçimi: {len(words)}\n\n"
        msg += ("Modelin sözlüğünde OLMAYANLAR (tanınamaz):\n" + "\n".join(missing)
                if missing else "Bütün kelimeler modelin sözlüğünde var.")
        messagebox.showinfo("Kontrol", msg)

    # ---------------------------------------------------------------- model
    def _model_ready(self) -> bool:
        return os.path.isdir(self.cfg.model_path)

    def _update_model_state(self) -> None:
        if self._model_ready():
            self.model_lbl.configure(text="Türkçe konuşma modeli: hazır ✓", foreground="green")
            self.model_btn.pack_forget()
        else:
            self.model_lbl.configure(text="Türkçe konuşma modeli: indirilmedi", foreground="#c0392b")

    def _download_model(self) -> None:
        self.model_btn.configure(state="disabled")
        self.model_bar.pack(side="right", padx=6)

        def work():
            try:
                download_model(os.path.join(self.base, "models"),
                               lambda p: self._ui(self.model_bar.configure, value=p))
                self._ui(self._model_done, None)
            except Exception as e:
                self._ui(self._model_done, e)

        threading.Thread(target=work, daemon=True).start()

    def _model_done(self, err) -> None:
        self.model_bar.pack_forget()
        self.model_btn.configure(state="normal")
        if err:
            messagebox.showerror("İndirme hatası", str(err))
        self._update_model_state()

    # ---------------------------------------------------------------- çalıştır
    def _toggle(self) -> None:
        if self.app:
            self.app.stop()
            return
        if not self._model_ready():
            messagebox.showwarning("Model yok", "Önce Ayarlar sekmesinden modeli indirin.")
            return
        if not self._save_settings():
            return
        self._save_words()
        self.start_btn.configure(state="disabled")
        self.status.configure(text="Başlatılıyor...", foreground="gray")
        self.nb.select(2)

        def work():
            from .app import App
            try:
                app = App(self.cfg, log=self.log)
                app.start()
                self._ui(self._started, app)
            except Exception as e:
                self.log(f"HATA: {e}")
                self._ui(self._stopped)

        threading.Thread(target=work, daemon=True).start()

    def _started(self, app) -> None:
        self.app = app
        self.start_btn.configure(text="■ Durdur", state="normal")
        self.status.configure(text=f"YAYINDA — gecikme {self.cfg.delay_ms} ms", foreground="green")

    def _stopped(self) -> None:
        self.app = None
        self.level.configure(value=0)
        self.start_btn.configure(text="▶ Başlat", state="normal")
        self.status.configure(text="Durdu", foreground="gray")

    # ---------------------------------------------------------------- kayıt
    def log(self, msg: str) -> None:
        self.logq.put(msg)  # her iş parçacığından güvenli

    def _ui(self, fn, *args, **kwargs) -> None:
        self.uiq.put((fn, args, kwargs))

    def _poll(self) -> None:
        while True:
            try:
                fn, args, kwargs = self.uiq.get_nowait()
            except queue.Empty:
                break
            fn(*args, **kwargs)
        while True:
            try:
                msg = self.logq.get_nowait()
            except queue.Empty:
                break
            tag = "bip" if msg.startswith("[BİP]") else "warn" if msg.startswith(("UYARI", "HATA")) else ""
            self.log_txt.configure(state="normal")
            self.log_txt.insert("end", msg + "\n", tag)
            self.log_txt.see("end")
            self.log_txt.configure(state="disabled")
        if self.app:
            if not self.app.running.is_set():  # hata nedeniyle durduysa
                self._stopped()
            else:
                self.level.configure(value=min(1.0, self.app.mic_level * 2))
        self.root.after(100, self._poll)

    def _on_close(self) -> None:
        if self.app:
            self.app.stop()
        self.root.destroy()


def main() -> None:
    root = tk.Tk()
    try:
        ttk.Style().theme_use("vista")
    except tk.TclError:
        pass
    MainWindow(root)
    root.mainloop()


if __name__ == "__main__":
    main()
