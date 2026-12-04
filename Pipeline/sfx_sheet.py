# contact sheet of spectrograms + numbers, to check the synthesised sounds without ears
import os, wave, sys
import numpy as np
import scipy.signal as sg
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
D = r"D:\Temp\Work_Process\Rigulite_Archer\out\sfx"
import re
names = sorted(f[:-4] for f in os.listdir(D) if f.endswith(".wav") and not f.startswith("_"))
if len(sys.argv) > 2: names = [n for n in names if re.search(sys.argv[2], n)]
part = int(sys.argv[1]) if len(sys.argv) > 1 else 0
per = 24
chunk = names[part * per:(part + 1) * per]
fig, axes = plt.subplots(4, 6, figsize=(18, 10))
for ax in axes.flat: ax.axis("off")
for ax, nm in zip(axes.flat, chunk):
    w = wave.open(os.path.join(D, nm + ".wav"))
    x = np.frombuffer(w.readframes(w.getnframes()), dtype="<i2").astype(float) / 32768
    f, t, S = sg.spectrogram(x, 44100, nperseg=1024, noverlap=896)
    ax.axis("on")
    ax.pcolormesh(t, f, 10 * np.log10(S + 1e-10), vmin=-95, vmax=-30, shading="auto", cmap="magma")
    ax.set_yscale("symlog", linthresh=200); ax.set_ylim(40, 16000)
    ax.set_yticks([100, 1000, 10000]); ax.set_yticklabels(["100", "1k", "10k"], fontsize=6)
    ax.tick_params(labelsize=6)
    ax.set_title("%s  %.2fs" % (nm, len(x) / 44100), fontsize=8)
    env = np.abs(sg.hilbert(x)); 
    ax2 = ax.twinx(); ax2.plot(np.arange(len(x)) / 44100, env, color="cyan", lw=0.4, alpha=0.7); ax2.set_ylim(0, 1); ax2.axis("off")
plt.tight_layout()
out = os.path.join(D, "_sheet_%d.png" % part)
plt.savefig(out, dpi=80)
print(out)
