"""Original stereo impact. Run with Python 3, no external samples."""
import math as m
from pathlib import Path
from random import Random
import struct, wave

rate = 48000
length = int(rate * 1.78)
out = Path(__file__).resolve().parents[2] / 'runtime/audio/EncounterIntro/impact.wav'
rand = Random(113)
def voice(side):
    low = mid = 0
    data = []
    for i in range(length):
        t = i/rate
        # A downward pitch sweep into the low hit, with a short metallic strike.
        body = m.tau * (48*t + 2.6*(1-m.exp(-62*t)) + 1.4*(1-m.exp(-8*t)))
        x = (m.sin(body) + .27*m.sin(2*body)) * .7*m.exp(-5.7*t)
        noise = rand.uniform(-1,1)
        low += .031*(noise-low)
        mid += .34*(noise-mid)
        x += .95*low*m.exp(-3.7*t) + .69*(mid-low)*m.exp(-21*t) + .37*(noise-mid)*m.exp(-51*t)
        for f,amp,decay in [(147,.19,6),(376,.11,6.5),(853,.064,5.7),(1329,.052,5),(2678,.03,8),(4810,.026,14)]:
            x += amp*m.sin(m.tau*f*(1+side*.0016)*t + 3*(1-m.exp(-90*t)))*m.exp(-decay*t)
        data.append(x*min(1,i/54))
    # Stagger reflections independently on each side.
    for delay, mix in [(0.037,.20),(.079,.16),(.143,.12),(.223,.085)]:
        n = int(rate * delay * (1+.084*side))
        for j in range(n,length):
            data[j] += data[j-n]*mix
    return [int(27500*m.tanh(1.34*x)*min(1,(length-i)/4500)) for i,x in enumerate(data)]

with wave.open(str(out),'wb') as wav:
    wav.setparams((2,2,rate,length,'NONE','NONE'))
    wav.writeframes(b''.join(struct.pack('<hh',l,r) for l,r in zip(voice(-1),voice(1))))
