// Shared by Aya and her settings window: which online voices to try, and how much of each is free.
const FREE_CHARACTERS = { elevenlabs: 10_000, google: 1_000_000, azure: 500_000 };
const STAY_FREE_SHARE = 0.9;

// ElevenLabs reports the real limit of the account; it wins over the number above.
const reportedLimits = new Map();

function freeLimit(account) {
  return reportedLimits.get(account.id) ?? FREE_CHARACTERS[account.service] ?? 0;
}

function voiceForSpeaking(account, stayFree) {
  const { id, service, voice, region } = account;
  return { id, service, voice, region, limit: stayFree ? Math.floor(freeLimit(account) * STAY_FREE_SHARE) : 0 };
}

function speakCommand(text, settings) {
  const voices = settings.voices.map((account) => voiceForSpeaking(account, settings.stayFree));
  return { cmd: "speak", text, voices, kokoroVoice: settings.voiceId, windowsVoice: settings.windowsVoice ?? "" };
}
