"""Bake the four Egyptian Cowboy loops. Run from the repository root with Python, numpy and scipy."""
from pathlib import Path
import numpy as np
from scipy.io import wavfile

out = Path("Assets/_DeadlyJenga/Presentation/Audio/CandyAudio/Resources/CandyAudio/EgyptianCowboy")
out.mkdir(exist_ok=True)
rate = 48000
rng = np.random.default_rng(81042)
tau = 2*np.pi

def clock(seconds):
    return np.arange(round(seconds*rate))/rate

def air(t, low, high):
    f = np.fft.rfftfreq(len(t), 1/rate)
    shape = (1-np.exp(-(f/low)**2))*np.exp(-(f/high)**2)/np.sqrt(f+10)
    a = np.fft.irfft(np.fft.rfft(rng.standard_normal(len(t)))*shape, n=len(t))
    return a/a.std()

def event(dst, start, signal):
    dst[(round(start*rate)+np.arange(len(signal)))%len(dst)] += signal

def save(name, data, rms):
    data *= min(rms/np.sqrt(np.mean(data**2)), .83/np.max(np.abs(data)))
    print(name, data.shape, "peak", round(np.max(np.abs(data)),3), "rms", round(np.sqrt(np.mean(data**2)),3))
    wavfile.write(out/(name+".wav"), rate, np.round(data*32767).astype(np.int16))

t = clock(24)
gust = (.55+.25*np.cos(tau*t/24)+.14*np.sin(tau*t/8+.4)+.06*np.cos(tau*t/3))
common = air(t,65,580)
def wind_channel(phase):
    veil = (.5+.46*np.sin(tau*t/12+phase))**3
    return gust*(common*.76+air(t,95,910)*.48)+veil*air(t,1800,5600)*.085
save("DuneWind", np.column_stack((wind_channel(0),wind_channel(.35))), .11)

t = clock(19)
porch = air(t,115,460)*.024
for start, hz, strength in [(1.4,146.83,1),(2.28,220,.65),(4.2,196,.56),(10.6,110,.9),(11.35,164.81,.72),(13.62,146.83,.54)]:
    u = clock(3.6)
    string = sum(np.sin(tau*hz*h*(1+.00006*h*h)*u)*np.sin(.63*h)*np.exp(-u*(1.3+.46*h))/h for h in range(1,12))
    pluck = strength*(1-np.exp(-u*180))*string
    for delay, gain in [(0,1),(.051,.15),(.092,.075)]:
        event(porch,start+delay,pluck*gain)
for start, duration in [(0.55,.78),(8.1,1.16),(16.4,.94)]:
    u = clock(duration)
    amp = np.sin(np.pi*u/duration)**2
    phase = tau*np.cumsum(165+55*amp+7*np.sin(32*u))/rate
    event(porch,start,.13*amp*(np.sin(phase)+.32*np.sin(3*phase)+.4*air(u,500,2100)))
save("SaloonPorch",porch,.083)

t = clock(17)
stone = .38*air(t,57,205)+.16*air(t,360,820)
for hz, spread in [(116,7),(183,11),(291,9),(417,7)]:
    f = np.fft.rfftfreq(len(t),1/rate)
    breath = np.fft.irfft(np.fft.rfft(rng.standard_normal(len(t)))*np.exp(-((f-hz)/spread)**2),n=len(t))
    stone += breath/breath.std()*.13*(.58+.34*np.sin(tau*t/17+rng.uniform(0,tau)))
for start in [3.2,11.8,12.26]:
    u = clock(.65)
    tap = (1-np.exp(-u*390))*np.exp(-u*17)*(np.sin(tau*781*u)+.4*np.sin(tau*1039*u))
    for delay,gain in [(0,.22),(.079,.12),(.147,.074),(.243,.035)]:
        event(stone,start+delay,tap*gain)
save("StoneBreath",stone,.095)

t = clock(6)
train = .083*air(t,48,245)
for i in range(24):
    u = clock(.42)
    puff = (1-np.exp(-u*85))*np.exp(-u*(14+i%2*3))
    event(train,i*.25,.83*(1-.12*(i%4))*puff*(air(u,155,2500)+.43*np.sin(tau*(111*u-45*u*u))))
    for off,gain in [(.036,.25),(.094,.13)]:
        clack = (1-np.exp(-u*420))*np.exp(-u*69)*(air(u,1100,5600)*.58+np.sin(tau*677*u)+.32*np.sin(tau*1193*u))
        event(train,i*.25+off,gain*clack)
save("TrestleSteam",train,.14)
