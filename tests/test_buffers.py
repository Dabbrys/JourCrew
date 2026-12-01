import numpy as np

from sansur.buffers import Censor, DelayFifo

RATE = 1000  # testte küçük örnekleme hızı yeterli
BLOCK = 10


def run(fifo, signal, n_out, censor=None):
    """Sinyali bloklar halinde it, aynı hızda çek (tam senkron cihazlar)."""
    out = []
    pos = 0
    for _ in range(n_out):
        if pos < len(signal):
            fifo.push(signal[pos:pos + BLOCK])
            pos += BLOCK
        block, start, real = fifo.pop(BLOCK)
        if censor:
            censor.apply(block, start, real)
        out.append(block[:, 0].copy())
    return np.concatenate(out)


def test_constant_delay():
    target = 200
    fifo = DelayFifo(1, target, 50)
    sig = np.arange(1, 1001, dtype=np.float32)
    out = run(fifo, sig, 120)
    first = np.flatnonzero(out)[0]
    # Tampon hedefe dolunca başlar (aynı adımda push+pop yapıldığı için bir blok erken)
    assert first == target - BLOCK
    assert np.array_equal(out[first:first + 500], sig[:500])


def test_drops_excess_when_input_faster():
    fifo = DelayFifo(1, 100, 30)
    for _ in range(50):
        fifo.push(np.ones(BLOCK))
    fifo.pop(BLOCK)
    assert fifo.size <= 100 and fifo.dropped > 0


def test_refills_after_silence_gap():
    fifo = DelayFifo(1, 100, 30)
    for _ in range(12):
        fifo.push(np.ones(BLOCK))
    real_total = sum(fifo.pop(BLOCK)[2] for _ in range(20))
    assert real_total == 120 and fifo.underruns == 1
    # Ses geri gelince tampon hedefe dolana kadar sessiz kalmalı
    fifo.push(np.ones(50))
    assert fifo.pop(BLOCK)[2] == 0


def test_censor_replaces_exact_interval_after_delay():
    target = 300
    fifo = DelayFifo(1, target, 50)
    censor = Censor(RATE, pad_ms=0, beep_hz=100, beep_gain=0.5, fade_ms=1)
    sig = np.zeros(2000, dtype=np.float32) + 0.1
    # 0.5-0.6 sn arası "kelime"; algılama gecikmeli gelse de çıkışa yetişir
    censor.add_seconds(0.5, 0.6)
    out = run(fifo, sig, 200, censor)
    d = target - BLOCK  # gerçek gecikme (bkz. test_constant_delay)
    region = out[d + 501: d + 599]
    assert np.abs(region - 0.1).max() > 0.2  # bip var
    assert np.allclose(out[d + 400: d + 500], 0.1)  # öncesi temiz
    assert np.allclose(out[d + 600: d + 700], 0.1)  # sonrası temiz


def test_censor_prunes_old_intervals():
    c = Censor(RATE, pad_ms=0)
    c.add_seconds(0.0, 0.1)
    block = np.zeros((BLOCK, 1), np.float32)
    assert c.apply(block, 500, BLOCK) == 0
    assert c._intervals == []
