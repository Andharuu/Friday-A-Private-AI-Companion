from supertonic import TTS

tts = TTS(auto_download=True)   # pertama kali unduh sekitar 400 MB
teks = "Wah, seharian debugging? Pantes capek. Bug yang mana sih yang bikin kesel?"

for nama in ("F1", "M1"):
    wav, _ = tts.synthesize(teks, voice_style=tts.get_voice_style(nama), lang="id")
    tts.save_audio(wav, nama + ".wav")
    print("jadi:", nama + ".wav")
