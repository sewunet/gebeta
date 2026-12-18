import { useEffect, useState } from "react";
import { Maximize, Minimize } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";

let audio: AudioContext | undefined;
/** Two short tones. Browsers allow sound only after a tap on the page, which the switch or any button gives. */
export function ring() {
  audio ??= new AudioContext();
  void audio.resume().then(() => [0, 0.25].forEach((at) => {
    const tone = audio!.createOscillator(), volume = audio!.createGain();
    tone.frequency.value = 880; volume.gain.value = 0.3;
    tone.connect(volume).connect(audio!.destination);
    tone.start(audio!.currentTime + at); tone.stop(audio!.currentTime + at + 0.18);
  }));
}

/** A setting of this device (the tablet in the kitchen, the till), kept in the browser. */
export function useDeviceSwitch(key: string, standard = false) {
  const [on, setOn] = useState(() => (localStorage.getItem(key) ?? (standard ? "on" : "off")) === "on");
  return [on, (v: boolean) => { localStorage.setItem(key, v ? "on" : "off"); setOn(v); }] as const;
}

/** The time, every so many milliseconds. */
export function useNow(every: number) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const timer = setInterval(() => setNow(Date.now()), every); return () => clearInterval(timer); }, [every]);
  return now;
}

/** Keeps the screen from going dark while this page is in front, where the browser can (it needs https). */
export function useAwake() {
  useEffect(() => {
    let lock: WakeLockSentinel | undefined, gone = false;
    const ask = () => {
      if (document.visibilityState === "visible") navigator.wakeLock?.request("screen").then((l) => { if (gone) void l.release(); else lock = l; }).catch(() => undefined);
    };
    ask();
    document.addEventListener("visibilitychange", ask);
    return () => { gone = true; document.removeEventListener("visibilitychange", ask); void lock?.release(); };
  }, []);
}

/** Language and full screen: the two switches of every full-screen page. */
export function ScreenButtons() {
  const { t, i18n } = useTranslation();
  const { savePreferences } = useSession();
  const [full, setFull] = useState(() => !!document.fullscreenElement);
  useEffect(() => { const on = () => setFull(!!document.fullscreenElement); document.addEventListener("fullscreenchange", on); return () => document.removeEventListener("fullscreenchange", on); }, []);
  const Glyph = full ? Minimize : Maximize;
  return <>
    <button type="button" className="bar-button" lang={i18n.language === "am" ? "en" : "am"} onClick={() => savePreferences({ language: i18n.language === "am" ? "en" : "am" })}>{i18n.language === "am" ? "EN" : "አማ"}</button>
    {document.fullscreenEnabled && <button type="button" className="bar-button wide-only" aria-label={t("pos.fullScreen")} title={t("pos.fullScreen")}
      onClick={() => void (full ? document.exitFullscreen() : document.documentElement.requestFullscreen()).catch(() => undefined)}><Glyph size={20} aria-hidden="true" /></button>}
  </>;
}
