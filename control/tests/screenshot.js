const shot = pc.screenshot('Orca', { maxSide: 800, format: 'jpeg' });
return { ok: shot.width === 800 && shot.bytes > 0, method: shot.method, format: shot.format, ms: shot.milliseconds };
