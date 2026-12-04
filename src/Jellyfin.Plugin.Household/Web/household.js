/* Household: the website's profile picker (Household plugin).
 * - "Switch profile" sits above Sign Out in the user menu (owner, Dec 1 2026).
 * - In a household, the picker shows after sign-in; a computer keeps the picked profile for rememberHours (default 24 h).
 * - Every profile picked once stays signed in on this browser; Jellyfin's Sign Out signs out all of them.
 * - Copy rule (owner): no explanatory text, only names, the PIN pad and short errors.
 * - 0.7.0 (owner): under the tiles only "Edit"; the "+" tile is "Create" (create or join a household) or "Add" (new profile,
 *   invites); Edit lists every member on its own row (order, then picture, name, PIN, age rating, remove) + Delete household.
 */
(function () {
  'use strict';
  if (window.__householdLoaded) return;
  window.__householdLoaded = true;

  var ES = (navigator.language || '').toLowerCase().indexOf('es') === 0;
  var L = ES ? {
    switchProfile: 'Cambiar perfil', who: '¿Quién está viendo?', manage: 'Administrar perfiles', done: 'Listo', create: 'Crear hogar', createShort: 'Crear', add: 'Agregar', edit: 'Editar', close: 'Cerrar', up: 'Subir', down: 'Bajar', left: 'Mover a la izquierda', right: 'Mover a la derecha',
    changePic: 'Cambiar foto', removePic: 'Quitar foto', choosePic: 'Elegir una foto', upload: 'Subir una foto', uploadSub: 'Desde este dispositivo', randomPic: 'Foto al azar', cancel: 'Cancelar', merge: 'Unir hogares', mergeIn: 'Traer otro hogar aquí', mergeOut: 'Mover este hogar a otro', mergeAsk: '¿Traer {0} ({1} perfiles) a este hogar?', mergeGo: 'Unir', mergeFull: 'Juntos tendrían {0} perfiles; el límite es {1}', merged: 'Hogares unidos', badCode: 'Ese código ya no es válido', sameHousehold: 'Es este mismo hogar', validUntil: 'Válido hasta {0}', randomSub: 'De todas las colecciones', rating: 'Clasificación por edad', noLimit: 'Sin límite',
    remove: 'Quitar del hogar', sureRemove: '¿Quitar a {0} del hogar?', sureLeave: '¿Salir de {0}?', sureHousehold: '¿Borrar el hogar?',
    pin: 'PIN', wrongPin: 'PIN incorrecto', locked: 'Bloqueado por un rato', ask: 'Pedir aprobación', waiting: 'Esperando…', denied: 'No aprobado',
    expired: 'La solicitud venció', invite: 'Invitar', link: 'Enlace de invitación', code: 'Código', user: 'Usuario', copy: 'Copiar', copied: 'Copiado',
    send: 'Enviar', sent: 'Enviado', name: 'Nombre', save: 'Guardar', setPin: 'Poner PIN', changePin: 'Cambiar PIN', removePin: 'Quitar PIN',
    currentPin: 'PIN actual', newPin: 'PIN nuevo', skipPin: 'No pedir PIN en este dispositivo', signOutAll: 'Cerrar sesión en todos los perfiles',
    join: 'Unirse', joinCode: 'Unirse con un código', invites: 'Invitaciones', accept: 'Aceptar', decline: 'Rechazar', leave: 'Salir del hogar',
    approve: 'Aprobar', deny: 'Rechazar', requests: 'Solicitudes', back: 'Atrás', error: 'No se pudo', invalid: 'La invitación ya no es válida',
    joined: 'Te uniste a {0}', from: '{0} te invitó a {1}', wants: '{0} quiere entrar a {1}', del: 'Borrar hogar',
    addProfile: 'Agregar perfil', newProfile: 'Perfil nuevo', newProfileSub: 'Un usuario nuevo en este servidor', inviteSub: 'Alguien con su propia cuenta', createSub: 'Empieza uno con esta cuenta', joinSub: 'Alguien te dio un código', shareLink: 'Compartir enlace', showCode: 'Mostrar código', byName: 'Invitar por nombre', linkSub: 'Envíaselo a la persona. Sirve por 7 días.', codeSub: 'Escríbelo en la otra cuenta. Sirve por 24 horas.', nameSub: 'Si la cuenta existe, la invitación aparece en su selector de perfiles.', newHint: 'Crea un usuario nuevo en este servidor. Sin contraseña, solo se abre desde aquí.', withSignIn: 'Darle su propio inicio de sesión', madeNoSignIn: 'Perfil creado, pero el inicio de sesión no se guardó: ', ownSignIn: 'Inicio de sesión propio', password: 'Contraseña', delProfile: 'Borrar perfil',
    sure: '¿Borrar {0} y su historial?', full: 'El hogar está lleno', taken: 'Ese usuario ya existe', badUser: 'Usuario no válido',
    weak: 'Mínimo 8 caracteres', ownerOnly: 'Solo el administrador del hogar'
  } : {
    switchProfile: 'Switch profile', who: "Who's watching?", manage: 'Manage profiles', done: 'Done', create: 'Create household', createShort: 'Create', add: 'Add', edit: 'Edit', close: 'Close', up: 'Move up', down: 'Move down', left: 'Move left', right: 'Move right',
    changePic: 'Change picture', removePic: 'Remove picture', choosePic: 'Choose a picture', upload: 'Upload a picture', uploadSub: 'From this device', randomPic: 'Random picture', cancel: 'Cancel', merge: 'Merge households', mergeIn: 'Bring another household here', mergeOut: 'Move this household into another', mergeAsk: 'Bring {0} ({1} profiles) into this household?', mergeGo: 'Merge', mergeFull: 'Together they would have {0} profiles; the limit is {1}', merged: 'Households merged', badCode: "That code isn't valid any more", sameHousehold: "That's this household", validUntil: 'Valid until {0}', randomSub: 'From every collection', rating: 'Age rating', noLimit: 'No limit',
    remove: 'Remove from household', sureRemove: 'Remove {0} from the household?', sureLeave: 'Leave {0}?', sureHousehold: 'Delete the household?',
    pin: 'PIN', wrongPin: 'Wrong PIN', locked: 'Locked for a while', ask: 'Ask for approval', waiting: 'Waiting…', denied: 'Not approved',
    expired: 'The request expired', invite: 'Invite', link: 'Invite link', code: 'Join code', user: 'Username', copy: 'Copy', copied: 'Copied',
    send: 'Send', sent: 'Sent', name: 'Name', save: 'Save', setPin: 'Set PIN', changePin: 'Change PIN', removePin: 'Remove PIN',
    currentPin: 'Current PIN', newPin: 'New PIN', skipPin: 'Skip PIN on this device', signOutAll: 'Sign out of all profiles',
    join: 'Join', joinCode: 'Join with a code', invites: 'Invitations', accept: 'Accept', decline: 'Decline', leave: 'Leave household',
    approve: 'Approve', deny: 'Deny', requests: 'Requests', back: 'Back', error: "Couldn't do that", invalid: "That invite isn't valid any more",
    joined: 'You joined {0}', from: '{0} invited you to {1}', wants: '{0} wants to open {1}', del: 'Delete household',
    addProfile: 'Add profile', newProfile: 'New profile', newProfileSub: 'A new user on this server', inviteSub: 'Someone with their own account', createSub: 'Start one with this account', joinSub: 'Someone gave you a code', shareLink: 'Share link', showCode: 'Show code', byName: 'Invite by name', linkSub: 'Send it to the person. It works for 7 days.', codeSub: 'Type it on the other account. It works for 24 hours.', nameSub: 'If that account exists, the invitation shows up in its profile picker.', newHint: 'Creates a new user on this server. Without a password it only opens from here.', withSignIn: 'Give it its own sign-in', madeNoSignIn: 'Profile made, but the sign-in was not saved: ', ownSignIn: 'Own sign-in', password: 'Password', delProfile: 'Delete profile',
    sure: 'Delete {0} and its history?', full: 'This household is full', taken: 'That username is taken', badUser: 'Not a valid username',
    weak: 'At least 8 characters', ownerOnly: 'Only the household admin'
  };
  function fmt(s) { var a = arguments; return s.replace(/\{(\d)\}/g, function (_, i) { return a[+i + 1]; }); }

  // ---------------------------------------------------------------- storage (per browser; wrapped: storage can be off)
  function lsGet(k) { try { return JSON.parse(localStorage.getItem(k) || 'null'); } catch (e) { return null; } }
  function lsSet(k, v) { try { if (v === null) localStorage.removeItem(k); else localStorage.setItem(k, JSON.stringify(v)); } catch (e) { /* ignore */ } }
  function sid() { return ApiClient.serverId(); }
  function tokens() { return lsGet('household.tokens.' + sid()) || {}; }
  function saveTokens(t) { lsSet('household.tokens.' + sid(), t); }
  function pick() { return lsGet('household.pick.' + sid()); }
  // 0.9.3 (owner: "while on the picker it should be like signed out, but not at the same time"): while "Who's watching?" is
  // up, jellyfin-web runs signed out. The profile's token sits in household.away {serverId: {t, u}} (the <head> gate moves it
  // there before jellyfin-web starts), so no Home, previews, playback or session runs as that profile. The picker uses it.
  function away() { try { var a = lsGet('household.away'); return a && window.ApiClient && a[sid()] || null; } catch (e) { return null; } }
  function clearAway() { var a = lsGet('household.away') || {}; try { delete a[sid()]; } catch (e) { /* ignore */ } lsSet('household.away', Object.keys(a).length ? a : null); }
  function curId() { var a = away(); return (a ? a.u : ApiClient.getCurrentUserId()).replace(/-/g, ''); }
  function curToken() { var a = away(); return a ? a.t : ApiClient.accessToken(); }
  /** Back to the profile that was set aside (✕, or no picker needed after all). */
  /** stop = the picker can't run here (plugin off, server unreachable): no more setting aside in this tab, or it would loop. */
  function restoreAway(stop) {
    var a = away(); if (!a) return false;
    if (stop) { try { sessionStorage.setItem('household.noAway', '1'); } catch (e) { /* ignore */ } }
    handBack(a.u, a.t);
    return true;
  }
  /** 0.9.5: signed-out jellyfin-web rewrites jellyfin_credentials (an in-page write was lost and the reload then looked like
   *  a sign-out), so the token goes back through the <head> gate on the next load (r:1), before jellyfin-web starts. */
  function handBack(userId, token) {
    var all = lsGet('household.away') || {};
    all[sid()] = { t: token, u: userId, r: 1 };
    lsSet('household.away', all);
    document.documentElement.classList.add('hh-gate');
    location.reload();
  }
  /** "Switch profile" from the menu: set this profile aside and start over signed out, straight into the picker. */
  function enterAway() {
    try { sessionStorage.removeItem('household.noAway'); } catch (e) { /* ignore */ }
    var c = lsGet('jellyfin_credentials') || { Servers: [] };
    var s = (c.Servers || []).find(function (x) { return x.Id === sid(); });
    if (!s || !s.AccessToken) { showPicker(); return; }
    var a = lsGet('household.away') || {};
    a[sid()] = { t: s.AccessToken, u: s.UserId };
    lsSet('household.away', a);
    s.AccessToken = null;
    lsSet('jellyfin_credentials', c);
    try { sessionStorage.setItem('cantvAuto', '1'); } catch (e) { /* ignore */ }   // cantv-auto.js must not sign in by itself
    document.documentElement.classList.add('hh-gate');
    location.hash = '#/home';
    location.reload();
  }
  function setPick(u) { lsSet('household.pick.' + sid(), { u: u, at: Date.now() }); }

  // ---------------------------------------------------------------- api
  function ready() { return window.ApiClient && ApiClient.serverId && (away() || ApiClient.accessToken && ApiClient.accessToken() && ApiClient.getCurrentUserId && ApiClient.getCurrentUserId()); }
  function auth(token) {
    return 'MediaBrowser Client="Jellyfin Web", Device="' + (navigator.userAgentData && navigator.userAgentData.platform || 'Web') + '", DeviceId="' +
      ApiClient.deviceId() + '", Version="household", Token="' + (token || curToken()) + '"';
  }
  function api(method, path, body, token) {
    var opts = { method: method, headers: { Authorization: auth(token), Accept: 'application/json' } };
    if (body !== undefined) { opts.headers['Content-Type'] = 'application/json'; opts.body = JSON.stringify(body); }
    return fetch(ApiClient.getUrl(path), opts).then(function (r) {
      if (r.status === 204) return null;
      return r.text().then(function (t) {
        var d = null; try { d = t ? JSON.parse(t) : null; } catch (e) { /* not json */ }
        if (!r.ok) { var err = new Error((d && d.message) || ('HTTP ' + r.status)); err.status = r.status; err.code = d && d.error; err.data = d; throw err; }
        return d;
      });
    });
  }
  function me() { return api('GET', 'household/me'); }
  function img(p) { return p.imageTag ? ApiClient.getUrl('Users/' + p.userId + '/Images/Primary', { tag: p.imageTag, maxHeight: 240, quality: 90 }) : null; }

  // ---------------------------------------------------------------- style
  var css = [
    // 0.7.4 (owner): round pictures and motion. Every screen fades up, tiles pop in one after another, the picked tile grows
    // while the others fade, rows slide when reordered. Nothing moves with "reduce motion" on.
    // 0.9.2 (owner, iPhone screenshot): Safari's floating toolbar showed the page's posters under the picker's bottom edge.
    // While the picker is open the page itself is hidden and can't scroll, so only the dark background is left behind the bars.
    'html.hh-open,html.hh-open body{background:#0b0b0d!important;overflow:hidden!important}html.hh-open body>*:not(.hh-ov):not(.hh-toast){visibility:hidden!important}',
    '.hh-ov{--hh-acc:var(--abyss-accent,245,245,247);--hh-r:var(--abyss-radius,12px);--hh-ease:var(--abyss-ease,cubic-bezier(.16,1,.3,1));--hh-glass:var(--abyss-glass-tint,42,42,42);position:fixed;inset:0;z-index:100000;background:radial-gradient(ellipse at top,#1a1a20 0%,#0b0b0d 60%);display:flex;color:#fff;font-family:inherit;overflow:auto;padding:32px 16px;box-sizing:border-box;animation:hhfade .25s ease-out}',
    '.hh-ov.hh-out{animation:hhfadeout .2s ease-in forwards;pointer-events:none}',
    '.hh-box{margin:auto;display:flex;flex-direction:column;align-items:center;width:100%;outline:none;animation:hhin .36s cubic-bezier(.2,.7,.2,1) backwards}',
    '.hh-title{font-size:clamp(1.6em,4vw,2.6em);font-weight:500;margin:0 0 1.2em;text-align:center}',
    '.hh-grid{display:flex;flex-wrap:wrap;gap:clamp(14px,3vw,32px);justify-content:center;max-width:960px}',
    '.hh-p{display:flex;flex-direction:column;align-items:center;gap:.6em;cursor:pointer;background:none;border:0;color:#ccc;font:inherit;width:clamp(96px,14vw,150px);outline:none;transition:color .2s,opacity .3s,transform .35s cubic-bezier(.2,.7,.2,1)}',
    '.hh-grid .hh-p{animation:hhpop .5s cubic-bezier(.2,.8,.25,1.15) backwards;animation-delay:calc(var(--i,0) * 60ms + 80ms)}',
    '.hh-p:hover .hh-av,.hh-p:focus-visible .hh-av{box-shadow:0 0 0 3px #0e0e11,0 0 0 6px #fff;transform:scale(1.06)}.hh-p:hover,.hh-p:focus-visible{color:#fff}.hh-p:active .hh-av{transform:scale(.97)}',
    '.hh-grid.hh-going .hh-p{opacity:.2;transform:scale(.92);pointer-events:none}.hh-grid.hh-going .hh-p.hh-on{opacity:1;transform:scale(1.1);color:#fff}',
    '.hh-av{width:100%;aspect-ratio:1;border-radius:50%;background:#2a2a30 center/cover no-repeat;font-weight:500;color:#fff;display:flex;align-items:center;justify-content:center;font-size:3em;position:relative;box-sizing:border-box;transition:transform .3s cubic-bezier(.2,.7,.2,1),box-shadow .3s,border-color .2s,color .2s}',
    '.hh-lock{position:absolute;right:1%;bottom:1%;width:30%;aspect-ratio:1;border-radius:50%;background:#16161a;box-shadow:0 0 0 2px #0e0e11;display:flex;align-items:center;justify-content:center;font-size:.28em}.hh-edit{position:absolute;inset:0;border-radius:50%;background:rgba(0,0,0,.55);display:flex;align-items:center;justify-content:center;font-size:.5em}',
    '.hh-pinav{width:110px;font-size:2.6em;animation:hhpop .45s cubic-bezier(.2,.8,.25,1.15) backwards}.hh-dot{transition:background .15s,border-color .15s}.hh-dot.new{animation:hhdot .22s ease-out}',
    '.hh-mem{animation:hhslide .4s cubic-bezier(.2,.7,.2,1) backwards;animation-delay:calc(var(--i,0) * 45ms + 60ms);transition:background .2s}.hh-mem:hover{border-color:rgba(255,255,255,.26)}.hh-card{animation:hhin .36s cubic-bezier(.2,.7,.2,1) backwards}',
    '@keyframes hhfade{from{opacity:0}}@keyframes hhfadeout{to{opacity:0}}@keyframes hhin{from{opacity:0;transform:translateY(14px)}}',
    '@keyframes hhpop{from{opacity:0;transform:translateY(16px) scale(.85)}}@keyframes hhslide{from{opacity:0;transform:translateX(-14px)}}@keyframes hhdot{50%{transform:scale(1.35)}}',
    '.hh-name{font-size:1.05em;text-align:center;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;max-width:100%}',
    '.hh-row{display:flex;gap:.8em;flex-wrap:wrap;justify-content:center;margin-top:2em}',
    '.hh-btn{background:rgba(255,255,255,.1);color:#fff;border:0;border-radius:999px;padding:.75em 1.6em;font:inherit;font-weight:700;cursor:pointer;transition:background .25s var(--hh-ease),color .25s,transform .15s,opacity .2s}.hh-btn:active{transform:scale(.97)}',
    '.hh-btn:hover{background:rgba(255,255,255,.22)}.hh-btn:focus-visible{outline:3px solid #fff;outline-offset:3px}.hh-btn.pri{background:#fff;color:#121212}.hh-btn.pri:hover{background:#e6e6e6}.hh-btn.danger{background:rgba(255,107,107,.15);color:#ff6b6b}.hh-btn.danger:hover{background:rgba(255,107,107,.25)}.hh-btn:disabled{opacity:.45;pointer-events:none}',
    '.hh-card,.hh-sheet{background:linear-gradient(180deg,rgba(52,52,62,.52),rgba(26,26,34,.59));-webkit-backdrop-filter:blur(30px) saturate(1.4);backdrop-filter:blur(30px) saturate(1.4);border:1px solid rgba(255,255,255,.16);box-shadow:0 24px 60px rgba(0,0,0,.45);box-sizing:border-box}',
    '.hh-card{border-radius:24px;padding:20px 22px;width:min(460px,100%);margin-top:1em}',
    '.hh-card h3{margin:.1em 0 .8em;font-weight:700}.hh-in{width:100%;box-sizing:border-box;background:rgba(255,255,255,.08);border:1.5px solid transparent;border-radius:16px;color:#fff;padding:.75em 1em;font:inherit;margin:.3em 0 .8em;transition:border-color .2s,background .2s}.hh-in:focus{outline:none;border-color:rgba(255,255,255,.55);background:rgba(255,255,255,.1)}.hh-in::placeholder{color:rgba(255,255,255,.45)}select.hh-in option{background:#1d1d24}',
    '.hh-sheet{width:min(440px,100%);border-radius:28px;padding:14px 18px 22px;animation:hhsheet .42s var(--hh-ease) backwards}@keyframes hhsheet{from{opacity:0;transform:translateY(18px) scale(.97)}}',
    '.hh-sh-head{display:grid;grid-template-columns:40px 1fr 40px;align-items:center;gap:8px;margin-bottom:14px}.hh-sh-title{text-align:center;font-weight:700;font-size:1.15em}',
    '.hh-round{width:40px;height:40px;border-radius:50%;border:0;background:rgba(255,255,255,.1);color:#fff;display:flex;align-items:center;justify-content:center;cursor:pointer;padding:0;transition:background .2s}.hh-round:hover{background:rgba(255,255,255,.22)}.hh-round:focus-visible{outline:3px solid #fff;outline-offset:2px}.hh-round.ghost{background:none;pointer-events:none}',
    '.hh-ico{font-size:22px;line-height:1;user-select:none}.hh-sh-body{display:flex;flex-direction:column;gap:12px}.hh-opts{display:flex;flex-direction:column;gap:4px}',
    '.hh-opt{display:flex;align-items:center;gap:12px;width:100%;padding:10px 12px;border-radius:16px;border:0;background:transparent;color:#fff;font:inherit;text-align:left;cursor:pointer;transition:background .25s var(--hh-ease),color .25s;animation:hhslide .4s var(--hh-ease) backwards;animation-delay:calc(var(--i,0) * 50ms + 120ms)}',
    '.hh-opt:hover{background:rgba(255,255,255,.12)}.hh-opt:focus-visible{background:#fff;color:#121212;outline:none}.hh-opt:disabled{opacity:.45;pointer-events:none}',
    '.hh-opt-ic{width:40px;height:40px;flex:0 0 40px;border-radius:50%;background:rgba(255,255,255,.1);display:flex;align-items:center;justify-content:center;transition:background .25s}.hh-opt:focus-visible .hh-opt-ic{background:rgba(0,0,0,.08)}',
    '.hh-opt-tx{flex:1;min-width:0;display:flex;flex-direction:column;gap:2px}.hh-opt-t{font-weight:700}.hh-opt-s{font-size:.85em;opacity:.65}.hh-opt>.hh-ico:last-child{opacity:.45;transition:transform .2s}.hh-opt:hover>.hh-ico:last-child{transform:translateX(3px)}',
    '.hh-fld{width:100%;box-sizing:border-box;height:50px;padding:0 16px;border-radius:16px;border:1.5px solid transparent;background:rgba(255,255,255,.08);color:#fff;font:inherit;font-size:1em;transition:border-color .2s,background .2s}.hh-fld::placeholder{color:rgba(255,255,255,.45)}.hh-fld:focus{outline:none;border-color:rgba(255,255,255,.55);background:rgba(255,255,255,.1)}',
    '.hh-fld.code{height:64px;text-align:center;font-size:1.6em;font-weight:700;letter-spacing:.25em;text-transform:uppercase}',
    '.hh-group{border-radius:16px;background:rgba(255,255,255,.08);border:1.5px solid transparent;overflow:hidden;transition:border-color .2s}.hh-group:focus-within{border-color:rgba(255,255,255,.55)}.hh-group .hh-fld{background:none;border:0;border-radius:0}.hh-group .hh-fld+.hh-fld{border-top:1px solid rgba(255,255,255,.1)}',
    '.hh-reveal{display:grid;grid-template-rows:0fr;opacity:0;transition:grid-template-rows .35s var(--hh-ease),opacity .3s}.hh-reveal.open{grid-template-rows:1fr;opacity:1}.hh-reveal>div{overflow:hidden;min-height:0}',
    '.hh-pill{height:50px;border-radius:999px;border:0;padding:0 22px;font:inherit;font-weight:700;font-size:1em;cursor:pointer;background:rgba(255,255,255,.1);color:#fff;transition:background .2s,transform .15s,opacity .2s;display:flex;align-items:center;justify-content:center;gap:8px}',
    '.hh-pill:hover{background:rgba(255,255,255,.22)}.hh-pill.pri{background:#fff;color:#121212}.hh-pill.pri:hover{background:#e6e6e6}.hh-pill:focus-visible{outline:3px solid #fff;outline-offset:3px}.hh-pill:active{transform:scale(.98)}.hh-pill:disabled{opacity:.45;pointer-events:none}',
    '.hh-switch{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:4px 4px;cursor:pointer;font-weight:600;position:relative}.hh-switch input{position:absolute;opacity:0;width:1px;height:1px;margin:0}',
    '.hh-track{width:46px;height:28px;border-radius:14px;background:rgba(255,255,255,.18);position:relative;flex:0 0 46px;transition:background .25s}.hh-track:after{content:"";position:absolute;top:3px;left:3px;width:22px;height:22px;border-radius:50%;background:#fff;transition:transform .3s var(--hh-ease),background .25s}',
    '.hh-switch input:checked+.hh-track{background:#fff}.hh-switch input:checked+.hh-track:after{transform:translateX(18px);background:#121212}.hh-switch input:focus-visible+.hh-track{outline:2px solid #fff;outline-offset:2px}',
    '.hh-status{text-align:center;color:#ff8a80;font-weight:600;font-size:.92em}.hh-status.ok{color:#a5d6a7}.hh-status:empty{display:none}.hh-say{font-size:.9em;color:rgba(255,255,255,.62);text-align:center;line-height:1.4}',
    '.hh-code{font-size:2.8em;font-weight:700;letter-spacing:.22em;text-align:center;margin:.1em 0 0;font-variant-numeric:tabular-nums;user-select:all;animation:hhpop .5s cubic-bezier(.2,.8,.25,1.15) backwards}',
    '.hh-hint{font-size:.85em;color:rgba(var(--hh-acc),.6);margin:-.4em 0 .8em}.hh-chk input{accent-color:rgb(var(--hh-acc))}.hh-card .hh-chk{justify-content:flex-start}',
    '.hh-dots{display:flex;gap:14px;justify-content:center;margin:1em 0}.hh-dot{width:16px;height:16px;border-radius:50%;border:2px solid #aaa}.hh-dot.on{background:#fff;border-color:#fff}',
    '.hh-pad{display:grid;grid-template-columns:repeat(3,72px);gap:12px;justify-content:center}.hh-key{height:56px;border-radius:50%;background:rgba(255,255,255,.1);border:0;color:#fff;font-size:1.4em;cursor:pointer;transition:background .15s,transform .1s}.hh-key:active{transform:scale(.9)}',
    '.hh-key:hover{background:rgba(255,255,255,.22)}.hh-key:focus-visible{background:#fff;color:#121212;outline:none}.hh-msg{min-height:1.4em;text-align:center;color:#ff8a80;font-weight:600;margin:.4em 0}.hh-shake{animation:hhs .3s}',
    '@keyframes hhs{25%{transform:translateX(-8px)}75%{transform:translateX(8px)}}',
    '.hh-big{font-size:2.4em;letter-spacing:.2em;text-align:center;font-family:monospace;margin:.4em 0}.hh-chk{display:flex;gap:.6em;align-items:center;justify-content:center;margin:.6em 0;color:#ccc}',
    '.hh-item{display:flex;justify-content:space-between;align-items:center;gap:.6em;padding:.5em 0;border-bottom:1px solid rgba(245,245,247,.08)}',
    '.hh-av.plus{background:transparent;border:2px dashed #555;box-sizing:border-box;color:#aaa;font-weight:300}.hh-p:hover .hh-av.plus,.hh-p:focus-visible .hh-av.plus{border-color:#fff;color:#fff;box-shadow:none}',
    '.hh-inline{display:flex;gap:8px;align-items:center;flex-wrap:wrap}.hh-inline .hh-in{margin:0;flex:1 1 160px;min-width:0}.hh-card h3{font-size:1.05em}',
    '.hh-sub{font-size:.8em;color:#999;display:flex;gap:.5em;align-items:center}.hh-chip{border:1px solid rgba(245,245,247,.25);border-radius:6px;padding:0 .4em;font-size:.95em}',
    '.hh-head{display:flex;flex-direction:column;align-items:center;gap:.6em;margin-bottom:.6em}.hh-head .hh-av{width:120px;cursor:pointer}.hh-head .hh-av:hover{box-shadow:0 0 0 3px #0e0e11,0 0 0 6px #fff;transform:scale(1.04)}',
    '.hh-head .hh-title{margin:0}.hh-foot{display:flex;flex-direction:column;align-items:center;gap:1.4em;margin-top:2em}.hh-link{background:none;border:0;color:#ff6b6b;font:inherit;cursor:pointer;text-decoration:underline;text-underline-offset:3px}',
    '.hh-x{position:fixed;top:16px;right:16px;width:44px;height:44px;border-radius:50%;background:rgba(255,255,255,.1);border:0;color:#fff;font-size:1.1em;cursor:pointer;z-index:2}.hh-x:hover{background:rgba(255,255,255,.22)}.hh-x:focus-visible{outline:3px solid #fff;outline-offset:2px}',
    '.hh-list{display:flex;flex-direction:column;gap:10px;width:min(520px,100%)}.hh-mem{display:flex;align-items:center;gap:10px;background:linear-gradient(180deg,rgba(52,52,62,.52),rgba(26,26,34,.59));border:1px solid rgba(255,255,255,.12);border-radius:20px;padding:10px 14px}',
    '.hh-move{display:flex;flex-direction:column;gap:4px}.hh-arrow{width:34px;height:26px;border-radius:999px;border:0;background:rgba(255,255,255,.1);color:#fff;transition:background .2s,color .2s;cursor:pointer;font-size:.75em}.hh-arrow:disabled{opacity:.25;cursor:default}.hh-arrow:not(:disabled):hover{background:rgba(255,255,255,.25)}',
    '.hh-grid.hh-editing{align-items:flex-start}.hh-cell{display:flex;flex-direction:column;align-items:center;gap:.8em}.hh-cell .hh-move{flex-direction:row;gap:8px}.hh-cell .hh-arrow{width:38px;height:30px;padding:0;display:flex;align-items:center;justify-content:center}.hh-cell .hh-arrow .hh-ico{font-size:20px}',
    '.hh-pen{position:absolute;inset:0;z-index:1;border-radius:50%;background:rgba(0,0,0,.45);display:flex;align-items:center;justify-content:center;transition:background .2s}.hh-pen .hh-ico{font-size:clamp(20px,2.6vw,28px);padding:.32em;border-radius:50%;border:2px solid rgba(255,255,255,.92);color:#fff}.hh-editing .hh-p:hover .hh-pen,.hh-editing .hh-p:focus-visible .hh-pen{background:rgba(0,0,0,.2)}.hh-editing .hh-lock{z-index:2}',
    '.hh-box.hh-still{animation:none}.hh-still .hh-title,.hh-still .hh-row,.hh-still .hh-foot,.hh-still .hh-pen,.hh-still .hh-move{animation:hhfade .28s ease-out}',
    '.hh-btn.hh-ibtn{width:42px;padding:0;display:inline-flex;align-items:center;justify-content:center}.hh-btn.hh-ibtn .hh-ico{font-size:20px}.hh-btn.hh-ibtn:not(:disabled):hover .hh-ico{transform:rotate(180deg)}.hh-ibtn .hh-ico{transition:transform .35s cubic-bezier(.2,.7,.2,1)}',
    '.hh-signwrap{display:flex;flex-direction:column;align-items:center;width:min(460px,100%)}.hh-signwrap>.hh-reveal{width:100%}.hh-signwrap .hh-card{width:100%;box-sizing:border-box}.hh-signbtn{display:inline-flex;align-items:center;gap:.5em;margin-top:.4em}.hh-signbtn .hh-ico{font-size:20px}',
    '.hh-link.hh-quiet{color:rgba(255,255,255,.78)}.hh-link.hh-quiet:hover{color:#fff}',
    '.hh-avrows{display:flex;flex-direction:column;gap:14px;max-height:min(52vh,460px);overflow-y:auto;margin:0 -4px;padding:0 4px}.hh-avsec{animation:hhslide .4s cubic-bezier(.2,.7,.2,1) backwards;animation-delay:calc(var(--i,0) * 50ms + 80ms)}.hh-avh{font-weight:700;font-size:.92em;opacity:.8;margin:0 2px 8px}',
    '.hh-avrow{display:flex;gap:10px;overflow-x:auto;padding:5px 5px 6px;scroll-snap-type:x proximity;scrollbar-width:none}.hh-avrow::-webkit-scrollbar{display:none}.hh-avpick{flex:0 0 64px;height:64px;border-radius:50%;border:0;padding:0;background:#2a2a30 center/cover no-repeat;cursor:pointer;scroll-snap-align:start;transition:transform .25s cubic-bezier(.2,.7,.2,1),box-shadow .2s}.hh-avpick:hover,.hh-avpick:focus-visible{transform:scale(1.07);box-shadow:0 0 0 3px #0e0e11,0 0 0 5px #fff;outline:none}.hh-avpick:active{transform:scale(.96)}',
    '.hh-open{flex:1;display:flex;align-items:center;gap:14px;background:none;border:0;color:#eee;font:inherit;cursor:pointer;text-align:left;min-width:0;padding:0}.hh-open .hh-name{text-align:left;flex:1}',
    '.hh-chev{font-size:1.6em;color:#777;transition:color .2s,transform .2s}.hh-open:hover .hh-chev,.hh-open:focus-visible .hh-chev{color:#fff;transform:translateX(3px)}.hh-pic{display:flex;align-items:center;gap:16px;flex-wrap:wrap}select.hh-in{appearance:auto}',
    '.hh-x{transition:color .2s,border-color .2s,transform .25s}.hh-x:hover{transform:rotate(90deg)}',
    '@media (prefers-reduced-motion:reduce){.hh-ov,.hh-ov *{animation:none!important;transition:none!important}}'
  ].join('');
  function addStyle() { if (document.getElementById('hh-style')) return; var s = document.createElement('style'); s.id = 'hh-style'; s.textContent = css; document.head.appendChild(s); }

  function el(tag, attrs, kids) {
    var e = document.createElement(tag);
    Object.keys(attrs || {}).forEach(function (k) {
      if (k === 'text') e.textContent = attrs[k];
      else if (k === 'onclick') e.addEventListener('click', attrs[k]);
      else if (k === 'style' && typeof attrs[k] === 'object') Object.assign(e.style, attrs[k]);
      else if (attrs[k] !== null && attrs[k] !== undefined) e.setAttribute(k, attrs[k]);
    });
    (kids || []).forEach(function (c) { if (c) e.appendChild(typeof c === 'string' ? document.createTextNode(c) : c); });
    return e;
  }

  // ---------------------------------------------------------------- overlay
  var ov = null;
  /**
   * Closes jellyfin-web's open MUI menus (the user menu "Switch profile" lives in). An open MUI menu keeps a focus trap that
   * pulls focus back to itself, so no field in the picker could be typed in (owner, Dec 2 2026; 0.7.6). Escape has to be
   * sent from inside that menu: one sent to document, or a click on the first backdrop (a hidden menu's), did nothing.
   */
  function closeMenus() {
    document.querySelectorAll('.MuiMenu-root:not(.MuiModal-hidden)').forEach(function (m) {
      var t = m.querySelector('[role=menu]') || m.firstElementChild || m;
      t.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    });
  }
  /** still = redraw in place (picker ↔ edit mode): no entrance animations, the caller slides the tiles (0.7.8). */
  function overlay(still) {
    addStyle();
    closeMenus();
    if (!ov) { ov = el('div', { class: 'hh-ov', role: 'dialog', 'aria-modal': 'true' }); document.body.appendChild(ov); }
    document.documentElement.classList.add('hh-open');
    uncover();
    ov.textContent = ''; if (!still) ov.scrollTop = 0;
    var box = el('div', { class: 'hh-box' + (still ? ' hh-still' : '') });
    ov.appendChild(box);
    return box;
  }
  function calm() { try { return window.matchMedia('(prefers-reduced-motion: reduce)').matches; } catch (e) { return false; } }
  function close() {
    if (restoreAway()) return;
    uncover();
    document.documentElement.classList.remove('hh-open');
    if (!ov) return;
    var o = ov; ov = null;
    if (calm()) { o.remove(); return; }
    o.classList.add('hh-out');
    setTimeout(function () { o.remove(); }, 200);
  }

  // ---------------------------------------------------------------- switching
  function deviceIdFor(userId) { return 'web-' + ApiClient.deviceId().slice(0, 40) + '-' + userId.slice(0, 8); }

  /** Make this browser use that profile's token (jellyfin-web's own credential store), then reload. */
  function apply(userId, token) {
    if (away()) { setPick(userId); handBack(userId, token); return; }
    var c = lsGet('jellyfin_credentials') || { Servers: [] };
    var s = (c.Servers || []).find(function (x) { return x.Id === sid(); });
    if (!s) return;
    s.AccessToken = token; s.UserId = userId; s.DateLastAccessed = Date.now();
    lsSet('jellyfin_credentials', c);
    clearAway();
    setPick(userId);
    location.hash = '#/home';
    location.reload();
  }

  function remember(userId, token, key) {
    var t = tokens();
    t[userId] = Object.assign(t[userId] || {}, token ? { t: token } : {}, key ? { k: key } : {});
    saveTokens(t);
  }

  function choose(p, extra) {
    var cur = curId();
    // A PIN profile always goes through household/switch (PIN or this browser's device key), even when it is the profile
    // already signed in here or one whose token this browser kept: the PIN guards the profile, not just the switch.
    if (p.userId === cur && !p.hasPin) { setPick(cur); close(); return; }
    if (p.userId === cur && !extra) remember(cur + '.own', curToken());   // so Sign Out still ends this session
    var saved = tokens()[p.userId];
    var chain = saved && saved.t && !extra && !p.hasPin
      ? api('GET', 'Users/Me', undefined, saved.t).then(function () { apply(p.userId, saved.t); return true; }, function () { var t = tokens(); if (t[p.userId]) delete t[p.userId].t; saveTokens(t); return false; })
      : Promise.resolve(false);
    chain.then(function (done) {
      if (done) return;
      var body = Object.assign({ userId: p.userId, deviceId: deviceIdFor(p.userId), deviceName: 'Web', deviceKey: (tokens()[p.userId] || {}).k }, extra || {});
      return api('POST', 'household/switch', body).then(function (r) {
        remember(p.userId, r.accessToken, r.deviceKey);
        apply(p.userId, r.accessToken);
      }, function (e) {
        if (e.code === 'needs_pin' || e.code === 'wrong_pin' || e.code === 'locked') {
          if (e.code === 'needs_pin' && (tokens()[p.userId] || {}).k) { var t = tokens(); delete t[p.userId].k; saveTokens(t); }
          pinPad(p, e, function (pin, skip) { choose(p, Object.assign({}, extra || {}, { pin: pin, rememberDevice: !!skip })); }, true);
        } else {
          toastMsg(L.error);
        }
      });
    });
  }

  // ---------------------------------------------------------------- PIN pad
  function pinPad(p, err, done, offerSkip) {
    var o = overlay();
    var entered = '', skip = false, grew = false;
    var pav = avatar(p); pav.classList.add('hh-pinav'); o.appendChild(pav);
    o.appendChild(el('div', { class: 'hh-name', style: { margin: '.6em 0 0', fontSize: '1.3em' }, text: p.name }));
    var dots = el('div', { class: 'hh-dots' });
    var msg = el('div', { class: 'hh-msg', text: err && err.code === 'wrong_pin' ? L.wrongPin : err && err.code === 'locked' ? L.locked : '' });
    function draw() { dots.textContent = ''; for (var i = 0; i < 4; i++) dots.appendChild(el('div', { class: 'hh-dot' + (i < entered.length ? ' on' : '') + (grew && i === entered.length - 1 ? ' new' : '') })); }
    function key(d) {
      grew = false;
      if (d === 'del') entered = entered.slice(0, -1);
      else if (entered.length < 4) { entered += d; grew = true; }
      draw();
      if (entered.length === 4) { var v = entered; entered = ''; setTimeout(function () { done(v, skip); }, 120); }
    }
    draw();
    o.appendChild(dots); o.appendChild(msg);
    if (err && err.code === 'wrong_pin') { dots.classList.add('hh-shake'); }
    var pad = el('div', { class: 'hh-pad' });
    ['1', '2', '3', '4', '5', '6', '7', '8', '9', '', '0', 'del'].forEach(function (d) {
      pad.appendChild(d ? el('button', { class: 'hh-key', type: 'button', 'aria-label': d === 'del' ? 'Delete' : d, text: d === 'del' ? '⌫' : d, onclick: function () { key(d); } }) : el('span'));
    });
    o.appendChild(pad);
    if (offerSkip) {
      var cb = el('input', { type: 'checkbox', id: 'hh-skip' });
      cb.addEventListener('change', function () { skip = cb.checked; });
      o.appendChild(el('label', { class: 'hh-chk', for: 'hh-skip' }, [cb, L.skipPin]));
    }
    o.appendChild(el('div', { class: 'hh-row' }, [el('button', { class: 'hh-btn', type: 'button', text: L.back, onclick: function () { showPicker(); } })]));
    o.tabIndex = -1; o.focus();
    o.onkeydown = function (ev) { if (/^[0-9]$/.test(ev.key)) key(ev.key); else if (ev.key === 'Backspace') key('del'); else if (ev.key === 'Escape') showPicker(); };
  }

  // ---------------------------------------------------------------- the picker (0.7.0, owner Dec 1 2026)
  // Tiles + one "+" tile ("Create" outside a household, "Add" inside one). The only button under the tiles is "Edit";
  // the corner ✕ closes it when closing is allowed (outside a household, or the pick is still remembered).
  var cache = null;
  var COLORS = ['#5b6ee1', '#d9534f', '#2e9e6b', '#c77d16', '#8e5bd6', '#1f8fb3', '#c2457c', '#6b8e23'];
  function colorOf(p) { var h = 2166136261, k = p.userId || p.name || ''; for (var i = 0; i < k.length; i++) h = Math.imul(h ^ k.charCodeAt(i), 16777619) >>> 0; return COLORS[((h ^ (h >>> 16)) >>> 0) % COLORS.length]; }
  function avatar(p, size) {
    var a = el('div', { class: 'hh-av', style: { backgroundImage: img(p) ? 'url("' + img(p) + '")' : '', backgroundColor: img(p) ? '' : colorOf(p) } }, [img(p) ? null : (p.name || '?').charAt(0).toUpperCase()]);
    if (size) { a.style.width = size; a.style.fontSize = '1.6em'; a.style.flex = '0 0 ' + size; }
    return a;
  }
  /** The picked tile grows while the others fade, then the pick goes on (straight away with "reduce motion"). */
  function picked(grid, tile, go) {
    if (calm() || grid.classList.contains('hh-going')) { if (!grid.classList.contains('hh-going')) go(); return; }
    grid.classList.add('hh-going'); tile.classList.add('hh-on');
    setTimeout(function () {
      go();
      setTimeout(function () { grid.classList.remove('hh-going'); tile.classList.remove('hh-on'); }, 1500);   // if the pick stayed on this screen
    }, 260);
  }
  function load() {
    var who = away() ? api('GET', 'Users/' + curId()) : ApiClient.getCurrentUser();
    return Promise.all([me(), who.catch(function () { return null; })]).then(function (res) {
      var m = res[0], u = res[1];
      cache = m;
      var cur = curId();
      m.list = m.household ? m.profiles : [{ userId: cur, name: u && u.Name || '', imageTag: u && u.PrimaryImageTag, isMe: true }];
      return m;
    });
  }

  /**
   * The picker. editing = Netflix-style edit mode (owner via Selfish, Dec 2 2026): the same row of tiles, each with a pencil
   * on the avatar, a tile opens that profile's page, "Edit" becomes "Done", the Add tile stays, and household-wide actions
   * sit under the row as plain links. No hint text (owner rule: the UI never explains itself).
   */
  function showPicker(editing) {
    editing = editing === true;
    return load().then(function (m) {
      if (editing && !m.household) editing = false;
      // Switching between the picker and edit mode: the tiles slide from where they were instead of popping in again.
      var was = {}, oldGrid = ov && ov.querySelector('.hh-grid[data-view]');
      if (oldGrid && !calm()) Array.prototype.forEach.call(oldGrid.children, function (t) { var r = t.getBoundingClientRect(); was[t.getAttribute('data-id')] = [r.left, r.top]; });
      var o = overlay(!!oldGrid);
      if (!editing && (!m.household || pickValid())) ov.appendChild(el('button', { class: 'hh-x', type: 'button', 'aria-label': L.close, text: '✕', onclick: close }));
      o.appendChild(el('div', { class: 'hh-title', text: editing ? L.manage : L.who }));
      var grid = el('div', { class: 'hh-grid' + (editing ? ' hh-editing' : ''), 'data-view': editing ? 'edit' : 'pick' });
      var order = m.list.slice();
      var drawn = !!oldGrid;
      /** Rects by data-id, for sliding tiles from where they were (FLIP). */
      function rects() { var b = {}; if (!calm()) Array.prototype.forEach.call(grid.children, function (t) { var r = t.getBoundingClientRect(); b[t.getAttribute('data-id')] = [r.left, r.top]; }); return b; }
      function slide(before) {
        if (!Element.prototype.animate || calm()) return;
        Array.prototype.forEach.call(grid.children, function (t) {
          var w = before[t.getAttribute('data-id')]; if (!w) return;
          var r = t.getBoundingClientRect(), dx = w[0] - r.left, dy = w[1] - r.top;
          if (dx || dy) t.animate([{ transform: 'translate(' + dx + 'px,' + dy + 'px)' }, { transform: 'none' }], { duration: 320, easing: 'cubic-bezier(.2,.7,.2,1)' });
        });
      }
      function drawTiles() {
        grid.textContent = '';
        order.forEach(function (p, i) {
          var av = avatar(p);
          if (p.hasPin) av.appendChild(el('span', { class: 'hh-lock', text: '🔒' }));
          if (editing) av.appendChild(el('span', { class: 'hh-pen', 'aria-hidden': 'true' }, [icon('edit')]));
          var tile = el('button', { class: 'hh-p', type: 'button', 'aria-label': editing ? L.edit + ' ' + p.name : null,
            onclick: function () { if (editing) editProfile(p); else picked(grid, tile, function () { choose(p); }); } }, [av, el('span', { class: 'hh-name', text: p.name })]);
          var cell = tile;
          if (editing && m.canReorder && order.length > 1) {
            cell = el('div', { class: 'hh-cell' }, [tile, el('div', { class: 'hh-move' }, [
              el('button', { class: 'hh-arrow', type: 'button', 'aria-label': L.left + ': ' + p.name, disabled: i === 0 ? 'disabled' : null, onclick: function () { move(i, -1); } }, [icon('chevron_left')]),
              el('button', { class: 'hh-arrow', type: 'button', 'aria-label': L.right + ': ' + p.name, disabled: i === order.length - 1 ? 'disabled' : null, onclick: function () { move(i, 1); } }, [icon('chevron_right')])])]);
          }
          cell.setAttribute('data-id', p.userId);
          grid.appendChild(cell);
        });
        if (!m.household) {
          grid.appendChild(el('button', { class: 'hh-p', type: 'button', 'aria-label': L.create, onclick: createMenu }, [el('div', { class: 'hh-av plus', text: '+' }), el('span', { class: 'hh-name', text: L.createShort })]));
        } else if (m.canAddProfile) {
          grid.appendChild(el('button', { class: 'hh-p', type: 'button', 'aria-label': L.add, 'data-id': '+', onclick: addMenu }, [el('div', { class: 'hh-av plus', text: '+' }), el('span', { class: 'hh-name', text: L.add })]));
        }
        Array.prototype.forEach.call(grid.children, function (t, i) {
          if (drawn) { t.style.animation = 'none'; if (t.firstChild && t.classList.contains('hh-cell')) t.firstChild.style.animation = 'none'; } else t.style.setProperty('--i', i);
        });
        drawn = true;
      }
      function move(i, d) {
        var j = i + d; if (j < 0 || j >= order.length) return;
        var b = rects(), t = order[i]; order[i] = order[j]; order[j] = t; drawTiles(); slide(b);
        var f = grid.querySelectorAll('.hh-arrow')[j * 2 + (d < 0 ? 0 : 1)]; if (f && !f.disabled) f.focus();
        api('PUT', 'household/order', { userIds: order.map(function (p) { return p.userId; }) }).then(null, function () { err(); showPicker(true); });
      }
      drawTiles();
      o.appendChild(grid);

      if (editing) {
        var foot = el('div', { class: 'hh-foot' }, [el('button', { class: 'hh-btn pri', type: 'button', text: L.done, onclick: function () { showPicker(); } })]);
        if (m.canMerge) {
          var mg = el('button', { class: 'hh-link hh-quiet', type: 'button', text: L.merge, onclick: mergeMenu });
          foot.appendChild(mg);
        }
        if (m.canDeleteHousehold) {
          var del = twoStep(L.del, L.sureHousehold, function (b) {
            api('DELETE', 'household/' + m.household.id).then(function () { inHousehold = false; showPicker(); }, function (e) { b.textContent = e.code === 'owner_only' ? L.ownerOnly : L.error; });
          });
          del.className = 'hh-link';
          foot.appendChild(del);
        }
        o.appendChild(foot);
        slide(was);
        o.tabIndex = -1;
        o.onkeydown = function (ev) { if (ev.key === 'Escape') showPicker(); };
        return;
      }

      (m.invites || []).forEach(function (i) {
        o.appendChild(el('div', { class: 'hh-card' }, [el('div', { text: fmt(L.from, i.from, i.household) }), el('div', { class: 'hh-row', style: { marginTop: '1em' } }, [
          el('button', { class: 'hh-btn pri', type: 'button', text: L.accept, onclick: function () { api('PUT', 'household/invites/' + i.id, { accept: true }).then(function () { showPicker(); }, err); } }),
          el('button', { class: 'hh-btn', type: 'button', text: L.decline, onclick: function () { api('PUT', 'household/invites/' + i.id, { accept: false }).then(function () { showPicker(); }, err); } })])]));
      });
      if (m.household) o.appendChild(el('div', { class: 'hh-row' }, [el('button', { class: 'hh-btn', type: 'button', text: L.edit, onclick: editList })]));
      slide(was);
    }, function () { close(); });
  }
  function err() { toastMsg(L.error); }
  function card(title, body) { return el('div', { class: 'hh-card' }, [title ? el('h3', { text: title }) : null].concat(body)); }
  function backRow(fn, label) { return el('div', { class: 'hh-row' }, [el('button', { class: 'hh-btn', type: 'button', text: label || L.back, onclick: fn })]); }
  /** A danger button that asks once more ("sure" text) before doing it. */
  function twoStep(label, sure, fn) {
    var b = el('button', { class: 'hh-btn danger', type: 'button', text: label }), armed = false;
    b.addEventListener('click', function () { if (!armed) { armed = true; b.textContent = sure; return; } fn(b); });
    return b;
  }

  // ---------------------------------------------------------------- "+" outside a household: create one or join one
  // ---------------------------------------------------------------- "+": app-style sheets (0.7.5, owner: "make it nicer kind of like the apps")
  // A glass panel with back / title / close, option rows with a round icon, glass fields and white pill buttons, the
  // way Selfish's household sheets look.
  function icon(name) { return el('span', { class: 'material-icons hh-ico', 'aria-hidden': 'true', text: name }); }
  function sheet(title, back) {
    var o = overlay();
    var body = el('div', { class: 'hh-sh-body' });
    o.appendChild(el('div', { class: 'hh-sheet', role: 'group', 'aria-label': title }, [
      el('div', { class: 'hh-sh-head' }, [
        back ? el('button', { class: 'hh-round', type: 'button', 'aria-label': L.back, onclick: back }, [icon('arrow_back')]) : el('span', { class: 'hh-round ghost' }),
        el('div', { class: 'hh-sh-title', text: title }),
        el('button', { class: 'hh-round', type: 'button', 'aria-label': L.close, onclick: function () { showPicker(); } }, [icon('close')])]),
      body]));
    o.onkeydown = function (ev) { if (ev.key === 'Escape') (back || showPicker)(); };
    return body;
  }
  function options(list) {
    var box = el('div', { class: 'hh-opts' });
    list.filter(Boolean).forEach(function (x, i) {
      var b = el('button', { class: 'hh-opt', type: 'button', onclick: function () { x[3](b); } }, [el('span', { class: 'hh-opt-ic' }, [icon(x[0])]),
        el('span', { class: 'hh-opt-tx' }, [el('span', { class: 'hh-opt-t', text: x[1] }), x[2] ? el('span', { class: 'hh-opt-s', text: x[2] }) : null]), icon('chevron_right')]);
      b.style.setProperty('--i', i);
      box.appendChild(b);
    });
    return box;
  }
  function field(attrs) { return el('input', Object.assign({ class: 'hh-fld', autocomplete: 'off', 'data-1p-ignore': '', 'data-lpignore': 'true', 'data-bwignore': '' }, attrs)); }
  function pill(text, fn, pri) { return el('button', { class: 'hh-pill' + (pri ? ' pri' : ''), type: 'button', text: text, onclick: fn }); }
  function status(ok) { return el('div', { class: 'hh-status' + (ok ? ' ok' : ''), role: 'status' }); }
  function onEnter(inputs, fn) { inputs.forEach(function (i) { i.addEventListener('keydown', function (ev) { if (ev.key === 'Enter') fn(); }); }); }

  // outside a household: create one, or join with a code
  function createMenu() {
    var b = sheet(L.createShort, null);
    var msg = status();
    b.appendChild(options([
      ['group_add', L.create, L.createSub, function (btn) {
        btn.disabled = true;
        api('POST', 'household', {}).then(function () { return load(); }).then(addMenu, function () { btn.disabled = false; msg.textContent = L.error; });
      }],
      ['pin', L.joinCode, L.joinSub, joinSheet]]));
    b.appendChild(msg);
  }
  function joinSheet() {
    var b = sheet(L.joinCode, createMenu);
    var inp = field({ class: 'hh-fld code', maxlength: '7', autocapitalize: 'characters', spellcheck: 'false', placeholder: 'ABC-123', 'aria-label': L.code });
    var msg = status(), go = pill(L.join, function () { if (inp.value.trim()) join({ code: inp.value }, msg); }, true);
    onEnter([inp], function () { go.click(); });
    b.appendChild(inp); b.appendChild(msg); b.appendChild(go);
    inp.focus();
  }
  function join(body, msg) {
    api('POST', 'household/join', body).then(function (r) { toastMsg(fmt(L.joined, r.household.name)); showPicker(); },
      function (e) { if (msg) msg.textContent = e.code === 'invalid_invite' ? L.invalid : e.code === 'household_full' ? L.full : L.error; else toastMsg(e.code === 'invalid_invite' ? L.invalid : L.error); });
  }

  // in a household: a new profile, or invite someone
  function addMenu() {
    var b = sheet(L.add, null);
    b.appendChild(options([
      !cache || cache.canAddProfile !== false ? ['person_add', L.newProfile, L.newProfileSub, newProfileSheet] : null,
      ['group', L.invite, L.inviteSub, inviteSheet]]));
  }
  function newProfileSheet() {
    var b = sheet(L.newProfile, addMenu);
    var name = field({ maxlength: '40', placeholder: L.name, 'aria-label': L.name });
    // Optional: the new user gets its own username and password straight away (the same claim route Edit uses).
    var own = el('input', { type: 'checkbox' });
    var user = field({ maxlength: '64', placeholder: L.user, 'aria-label': L.user });
    var pass = el('input', { class: 'hh-fld', type: 'password', autocomplete: 'new-password', maxlength: '128', placeholder: L.password, 'aria-label': L.password });
    var reveal = el('div', { class: 'hh-reveal', inert: '' }, [el('div', null, [el('div', { class: 'hh-group' }, [user, pass])])]);
    own.addEventListener('change', function () {
      reveal.classList.toggle('open', own.checked);
      if (own.checked) { reveal.removeAttribute('inert'); setTimeout(function () { user.focus(); }, 60); } else reveal.setAttribute('inert', '');
    });
    var msg = status(), save = pill(L.save, go, true);
    function go() {
      if (!name.value.trim()) { name.focus(); return; }
      var withSignIn = own.checked && user.value.trim() && pass.value;
      save.disabled = true; msg.textContent = '';
      api('POST', 'household/profiles', { name: name.value.trim() }).then(function (r) {
        if (!withSignIn || !r || !r.userId) return showPicker();
        return api('POST', 'household/profiles/' + r.userId + '/claim', { username: user.value.trim(), password: pass.value }).then(function () { showPicker(); }, function (e) {
          save.disabled = false; name.value = ''; own.checked = false; own.dispatchEvent(new Event('change'));
          msg.textContent = L.madeNoSignIn + (e.code === 'username_taken' ? L.taken : e.code === 'bad_username' ? L.badUser : e.code === 'weak_password' ? L.weak : L.error);
        });
      }, function (e) { save.disabled = false; msg.textContent = e.code === 'household_full' ? L.full : L.error; });
    }
    onEnter([name, pass], go);
    [el('div', { class: 'hh-say', text: L.newHint }), name, el('label', { class: 'hh-switch' }, [el('span', { text: L.withSignIn }), own, el('span', { class: 'hh-track', 'aria-hidden': 'true' })]),
      reveal, msg, save].forEach(function (x) { b.appendChild(x); });
    name.focus();
  }
  function inviteSheet() {
    var b = sheet(L.invite, addMenu);
    var msg = status();
    b.appendChild(options([
      ['link', L.shareLink, null, function (btn) {
        btn.disabled = true;
        api('POST', 'household/invites/link').then(function (r) { linkSheet(location.origin + location.pathname + '#/household/join?t=' + encodeURIComponent(r.token)); }, function () { btn.disabled = false; msg.textContent = L.error; });
      }],
      ['qr_code_2', L.showCode, null, function (btn) {
        btn.disabled = true;
        api('POST', 'household/invites/code').then(function (r) { codeSheet(r.code); }, function () { btn.disabled = false; msg.textContent = L.error; });
      }],
      ['alternate_email', L.byName, null, nameSheet]]));
    b.appendChild(msg);
  }
  function linkSheet(url) {
    var b = sheet(L.shareLink, inviteSheet);
    var li = field({ readonly: 'readonly', value: url, 'aria-label': L.shareLink });
    li.addEventListener('focus', function () { li.select(); });
    var msg = status(true);
    var copy = pill(L.copy, function () {
      li.select();
      try { navigator.clipboard.writeText(url).then(function () { msg.textContent = L.copied; }, function () { document.execCommand('copy'); msg.textContent = L.copied; }); } catch (x) { msg.textContent = ''; }
    }, true);
    copy.insertBefore(icon('content_copy'), copy.firstChild);
    [el('div', { class: 'hh-say', text: L.linkSub }), li, msg, copy].forEach(function (x) { b.appendChild(x); });
  }
  function codeSheet(code) {
    var b = sheet(L.showCode, inviteSheet);
    [el('div', { class: 'hh-code', text: code.slice(0, 3) + '-' + code.slice(3) }), el('div', { class: 'hh-say', text: L.codeSub }), pill(L.done, function () { showPicker(); }, true)]
      .forEach(function (x) { b.appendChild(x); });
  }
  function nameSheet() {
    var b = sheet(L.byName, inviteSheet);
    var u = field({ maxlength: '64', placeholder: L.user, 'aria-label': L.user });
    var msg = status(true), go = pill(L.invite, send, true);
    function send() {
      if (!u.value.trim()) { u.focus(); return; }
      go.disabled = true; msg.textContent = '';
      api('POST', 'household/invites', { userName: u.value.trim() }).then(function () { go.disabled = false; msg.className = 'hh-status ok'; msg.textContent = L.sent; u.value = ''; },
        function () { go.disabled = false; msg.className = 'hh-status'; msg.textContent = L.error; });
    }
    onEnter([u], send);
    [el('div', { class: 'hh-say', text: L.nameSub }), u, msg, go].forEach(function (x) { b.appendChild(x); });
    u.focus();
  }

  // ---------------------------------------------------------------- merging households (0.8.0, owner Dec 2 2026)
  function mergeMenu() {
    var b = sheet(L.merge, function () { showPicker(true); });
    b.appendChild(options([
      ['call_merge', L.mergeIn, null, mergeInSheet],
      ['move_down', L.mergeOut, null, function (btn) {
        btn.disabled = true;
        api('POST', 'household/merge/code').then(function (r) {
          var bb = sheet(L.mergeOut, mergeMenu);
          var code = r.code || '';
          var until = ''; try { until = new Date(r.expiresAt).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }); } catch (e) { /* ignore */ }
          [el('div', { class: 'hh-code', text: code.slice(0, 3) + '-' + code.slice(3) }), el('div', { class: 'hh-say', text: until ? fmt(L.validUntil, until) : '' }), pill(L.done, function () { showPicker(true); }, true)]
            .forEach(function (x) { bb.appendChild(x); });
        }, function () { btn.disabled = false; err(); });
      }]]));
  }
  function mergeInSheet() {
    var b = sheet(L.mergeIn, mergeMenu);
    var code = field({ maxlength: '7', placeholder: 'ABC-123', 'aria-label': L.code, autocapitalize: 'characters', class: 'hh-fld code' });
    var msg = status();
    var go = pill(L.mergeGo, check, true);
    function check() {
      msg.textContent = ''; go.disabled = true;
      api('POST', 'household/merge/preview', { code: code.value }).then(function (r) {
        go.disabled = false;
        if (!r.fits) { msg.textContent = fmt(L.mergeFull, r.total, r.maxProfiles); return; }
        var cb = sheet(L.merge, mergeInSheet);
        var cmsg = status();
        var yes = pill(L.mergeGo, function () {
          yes.disabled = true;
          api('POST', 'household/merge', { code: code.value }).then(function () { toastMsg(L.merged); showPicker(true); }, function (e) {
            yes.disabled = false;
            cmsg.textContent = e.code === 'household_full' ? fmt(L.mergeFull, e.total, e.maxProfiles) : e.code === 'invalid_code' ? L.badCode : L.error;
          });
        }, true);
        [el('div', { class: 'hh-say', text: fmt(L.mergeAsk, r.household.name, r.profiles) }), cmsg, yes, pill(L.cancel, mergeMenu)].forEach(function (x) { cb.appendChild(x); });
      }, function (e) {
        go.disabled = false;
        msg.textContent = e.code === 'invalid_code' ? L.badCode : e.code === 'same_household' ? L.sameHousehold : e.code === 'rate_limited' ? L.locked : L.error;
      });
    }
    onEnter([code], check);
    [code, msg, go].forEach(function (x) { b.appendChild(x); });
    code.focus();
  }

  // ---------------------------------------------------------------- Edit = the picker in edit mode (0.7.6)
  function editList() { return showPicker(true); }

  // ---------------------------------------------------------------- one member: picture, name, PIN, age rating, sign-in, remove
  var ratings = null;
  function ratingName(rt) { return ratingList().then(function (list) { var x = list.filter(function (r) { return r.score === rt.score && (r.subScore || 0) === (rt.subScore || 0); })[0]; return x ? x.name : null; }); }
  function ratingList() { if (!ratings) ratings = api('GET', 'household/ratings').catch(function () { ratings = null; return []; }); return ratings; }

  /** Square-crops and shrinks a picked image to a 512 px JPEG; resolves with its base64 (no data: prefix). */
  function shrink(file) {
    return new Promise(function (resolve, reject) {
      var url = URL.createObjectURL(file), im = new Image();
      im.onload = function () {
        var s = Math.min(im.naturalWidth, im.naturalHeight), n = Math.min(512, s), c = document.createElement('canvas');
        c.width = c.height = n;
        c.getContext('2d').drawImage(im, (im.naturalWidth - s) / 2, (im.naturalHeight - s) / 2, s, s, 0, 0, n, n);
        URL.revokeObjectURL(url);
        resolve(c.toDataURL('image/jpeg', 0.88).split(',')[1]);
      };
      im.onerror = function () { URL.revokeObjectURL(url); reject(new Error('image')); };
      im.src = url;
    });
  }

  function editProfile(p, unlock) {
    var m = cache || {};
    var o = overlay();
    unlock = unlock || {};
    function proof() { return Object.assign({}, unlock, { deviceKey: (tokens()[p.userId] || {}).k }); }
    function retry(fn) {
      return function (e) {
        if (e.code === 'needs_pin' || e.code === 'wrong_pin' || e.code === 'locked') pinPad(p, e, function (pin) { unlock.pin = pin; editProfile(p, unlock); fn(); }, false);
        else err();
      };
    }
    function reopen() { load().then(function (mm) { var np = mm.list.filter(function (x) { return x.userId === p.userId; })[0]; if (np) editProfile(np, unlock); else editList(); }); }

    // picture (click it to change)
    var file = el('input', { type: 'file', accept: 'image/*', style: { display: 'none' } });
    file.addEventListener('change', function upload() {
      var f = file.files && file.files[0]; if (!f) return;
      shrink(f).then(function (data) {
        var send = function () { api('PUT', 'household/profiles/' + p.userId + '/image', Object.assign({ data: data }, proof())).then(reopen, retry(send)); };
        send();
      }, err);
    });
    function pickFile() { file.value = ''; file.click(); }
    // 0.7.9: a chooser sheet: Upload, then one row per preset collection (owner, Dec 2 2026).
    // 0.7.11 (owner, Dec 2 2026): a random preset from every collection, saved at once.
    var presets = null;
    function allPresets() {
      if (!presets) presets = api('GET', 'household/avatars').then(function (cols) {
        return (cols || []).reduce(function (a, c) { return a.concat(c.images || []); }, []);
      }, function (e) { presets = null; throw e; });
      return presets;
    }
    function randomPic(btn) {
      if (btn) btn.disabled = true;
      allPresets().then(function (all) {
        if (!all.length) { if (btn) btn.disabled = false; return; }
        var im = all[Math.floor(Math.random() * all.length)];
        var send = function () { api('PUT', 'household/profiles/' + p.userId + '/image', Object.assign({ preset: im.id }, proof())).then(reopen, function (e) { if (btn) btn.disabled = false; retry(send)(e); }); };
        send();
      }, function () { if (btn) btn.disabled = false; err(); });
    }
    function chooser() {
      var b = sheet(L.choosePic, function () { editProfile(p, unlock); });
      b.appendChild(options([['upload', L.upload, L.uploadSub, pickFile], ['shuffle', L.randomPic, L.randomSub, randomPic]]));
      b.appendChild(file);
      var rows = el('div', { class: 'hh-avrows' });
      b.appendChild(rows);
      // 0.7.14: ~2,300 presets in ~200 rows: a row's pictures load only when the row comes near view.
      var lazy = window.IntersectionObserver ? new IntersectionObserver(function (es) {
        es.forEach(function (e) {
          if (!e.isIntersecting) return;
          lazy.unobserve(e.target);
          Array.prototype.forEach.call(e.target.querySelectorAll('.hh-avpick[data-src]'), function (bt) { bt.style.backgroundImage = 'url("' + bt.getAttribute('data-src') + '")'; bt.removeAttribute('data-src'); });
        });
      }, { root: rows, rootMargin: '240px 0px' }) : null;
      api('GET', 'household/avatars').then(function (cols) {
        (cols || []).filter(function (c) { return c.images && c.images.length; }).forEach(function (c, i) {
          var row = el('div', { class: 'hh-avrow' });
          // A mouse wheel scrolls a long row sideways (no scrollbar shown).
          row.addEventListener('wheel', function (ev) { if (row.scrollWidth > row.clientWidth && Math.abs(ev.deltaY) > Math.abs(ev.deltaX)) { row.scrollLeft += ev.deltaY; ev.preventDefault(); } }, { passive: false });
          c.images.forEach(function (im) {
            row.appendChild(el('button', { class: 'hh-avpick', type: 'button', 'aria-label': c.name, 'data-src': lazy ? ApiClient.getUrl(im.url) : null, style: lazy ? {} : { backgroundImage: 'url("' + ApiClient.getUrl(im.url) + '")' },
              onclick: function send() { api('PUT', 'household/profiles/' + p.userId + '/image', Object.assign({ preset: im.id }, proof())).then(reopen, retry(send)); } }));
          });
          var sec = el('div', { class: 'hh-avsec' }, [el('div', { class: 'hh-avh', text: c.name }), row]);
          sec.style.setProperty('--i', Math.min(i, 8));
          rows.appendChild(sec);
          if (lazy) lazy.observe(sec);
        });
      }, function () { /* presets unavailable: Upload still works */ });
    }
    var big = avatar(p); big.setAttribute('role', 'button'); big.setAttribute('tabindex', '0'); big.setAttribute('aria-label', L.changePic); big.style.fontSize = '3.4em';
    big.addEventListener('click', chooser); big.addEventListener('keydown', function (ev) { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); chooser(); } });
    var picBtns = [el('button', { class: 'hh-btn', type: 'button', text: L.changePic, onclick: chooser })];
    {
      var rnd = el('button', { class: 'hh-btn hh-ibtn', type: 'button', 'aria-label': L.randomPic, title: L.randomPic, onclick: function () { randomPic(rnd); } }, [icon('shuffle')]);
      picBtns.push(rnd);
    }
    if (p.imageTag) {
      picBtns.push(el('button', { class: 'hh-btn', type: 'button', text: L.removePic, onclick: function rm() { api('DELETE', 'household/profiles/' + p.userId + '/image', proof()).then(reopen, retry(rm)); } }));
    }
    o.appendChild(el('div', { class: 'hh-head' }, [big, el('div', { class: 'hh-title', text: p.name }), el('div', { class: 'hh-row', style: { marginTop: 0 } }, picBtns), file]));

    // name
    var nameIn = el('input', { class: 'hh-in', value: p.name, maxlength: '40' });
    o.appendChild(card(L.name, [el('div', { class: 'hh-inline' }, [nameIn, el('button', { class: 'hh-btn pri', type: 'button', text: L.save, onclick: function save() {
      api('PUT', 'household/profiles/' + p.userId, Object.assign({ name: nameIn.value }, proof())).then(function () { p.name = nameIn.value; toastMsg(L.save + ' ✓'); }, retry(save));
    } })])]));

    // PIN
    var pinCard = card(L.pin, []);
    var newIn = el('input', { class: 'hh-in', inputmode: 'numeric', maxlength: '4', autocomplete: 'off', placeholder: L.newPin });
    var curIn = el('input', { class: 'hh-in', inputmode: 'numeric', maxlength: '4', placeholder: L.currentPin });
    if (p.hasPin && !p.isMe) pinCard.appendChild(curIn);
    var pinRow = el('div', { class: 'hh-inline' }, [newIn]);
    pinCard.appendChild(pinRow);
    pinRow.appendChild(el('button', { class: 'hh-btn pri', type: 'button', text: p.hasPin ? L.changePin : L.setPin, onclick: function () {
      api('PUT', 'household/profiles/' + p.userId + '/pin', { newPin: newIn.value, pin: curIn.value || unlock.pin }).then(reopen, function (e) { toastMsg(e.code === 'wrong_pin' ? L.wrongPin : e.code === 'locked' ? L.locked : L.error); });
    } }));
    if (p.hasPin) {
      pinRow.appendChild(el('button', { class: 'hh-btn danger', type: 'button', text: L.removePin, onclick: function () {
        api('DELETE', 'household/profiles/' + p.userId + '/pin', { pin: curIn.value || unlock.pin }).then(reopen, function (e) { toastMsg(e.code === 'wrong_pin' ? L.wrongPin : L.error); });
      } }));
      var has = !!(tokens()[p.userId] || {}).k;
      var cb = el('input', { type: 'checkbox', id: 'hh-skip2' }); cb.checked = has;
      cb.addEventListener('change', function () {
        if (!cb.checked) { var t = tokens(); if (t[p.userId]) delete t[p.userId].k; saveTokens(t); return; }
        var ask = function (pinv) {
          api('POST', 'household/profiles/' + p.userId + '/devices', { pin: pinv, deviceName: 'Web' }).then(function (r) { remember(p.userId, null, r.deviceKey); editProfile(p, unlock); },
            function (e) { cb.checked = false; if (e.code === 'needs_pin' || e.code === 'wrong_pin') pinPad(p, e, function (v) { unlock.pin = v; editProfile(p, unlock); ask(v); }, false); else err(); });
        };
        ask(curIn.value || unlock.pin);
      });
      pinCard.appendChild(el('label', { class: 'hh-chk', for: 'hh-skip2' }, [cb, L.skipPin]));
    }
    o.appendChild(pinCard);

    // age rating (adults, on created profiles and profiles that already have limits)
    if (p.canRate) {
      var sel = el('select', { class: 'hh-in' }, [el('option', { value: '', text: L.noLimit })]);
      var rcard = card(L.rating, [sel]);
      o.appendChild(rcard);
      ratingList().then(function (list) {
        list.forEach(function (r) {
          var v = r.score + ':' + (r.subScore == null ? '' : r.subScore);
          var opt = el('option', { value: v, text: r.name });
          if (p.rating && p.rating.score === r.score && (p.rating.subScore || 0) === (r.subScore || 0)) opt.selected = true;
          sel.appendChild(opt);
        });
      });
      sel.addEventListener('change', function () {
        var parts = sel.value ? sel.value.split(':') : null;
        var body = parts ? { score: +parts[0], subScore: parts[1] === '' ? null : +parts[1] } : { score: null, subScore: null };
        api('PUT', 'household/profiles/' + p.userId + '/rating', body).then(function () { p.rating = parts ? body : null; toastMsg(L.save + ' ✓'); }, err);
      });
    }

    // own sign-in, for a profile made here
    if (p.ownSignIn === false) {
      var uIn = el('input', { class: 'hh-in', autocomplete: 'off', maxlength: '64', placeholder: L.user });
      var pIn = el('input', { class: 'hh-in', type: 'password', autocomplete: 'new-password', maxlength: '128', placeholder: L.password });
      var cmsg = el('div', { class: 'hh-msg' });
      // 0.7.12 (owner): a created profile is linked (no sign-in of its own) by default, so only a button shows; it opens the form.
      var signBtn = el('button', { class: 'hh-btn hh-signbtn', type: 'button', onclick: function () { openSign(true); } }, [icon('key'), el('span', { text: L.withSignIn })]);
      var signForm = el('div', { class: 'hh-reveal', inert: '' });
      function openSign(on) {
        signForm.classList.toggle('open', on);
        signBtn.style.display = on ? 'none' : '';
        if (on) { signForm.removeAttribute('inert'); setTimeout(function () { uIn.focus(); }, 60); } else { signForm.setAttribute('inert', ''); cmsg.textContent = ''; }
      }
      o.appendChild(el('div', { class: 'hh-signwrap' }, [signBtn, signForm]));
      signForm.appendChild(el('div', null, [card(L.ownSignIn, [uIn, pIn, cmsg, el('div', { class: 'hh-row', style: { marginTop: '.4em', justifyContent: 'flex-start' } }, [el('button', { class: 'hh-btn pri', type: 'button', text: L.save, onclick: function claim() {
        api('POST', 'household/profiles/' + p.userId + '/claim', Object.assign({ username: uIn.value.trim(), password: pIn.value }, proof())).then(reopen, function (e) {
          if (e.code === 'needs_pin' || e.code === 'wrong_pin' || e.code === 'locked') return retry(claim)(e);
          cmsg.textContent = e.code === 'username_taken' ? L.taken : e.code === 'bad_username' ? L.badUser : e.code === 'weak_password' ? L.weak : L.error;
        });
      } }), el('button', { class: 'hh-btn', type: 'button', text: L.cancel, onclick: function () { openSign(false); } })])])]));
    }

    // Back, then leave / remove / delete as a quiet link (same as the Edit list)
    var row = el('div', { class: 'hh-foot' }, [el('button', { class: 'hh-btn pri', type: 'button', text: L.back, onclick: editList })]);
    function quiet(b) { b.className = 'hh-link'; return b; }
    if (p.isMe) {
      row.appendChild(quiet(twoStep(L.leave, fmt(L.sureLeave, m.household ? m.household.name : ''), function () {
        api('DELETE', 'household/me/membership').then(function () { inHousehold = false; showPicker(); }, err);
      })));
    } else if (p.ownSignIn === false) {
      row.appendChild(quiet(twoStep(L.delProfile, fmt(L.sure, p.name), function del() {
        api('DELETE', 'household/profiles/' + p.userId, proof()).then(function () { var t = tokens(); delete t[p.userId]; saveTokens(t); editList(); },
          function (e) { if (e.code === 'needs_pin' || e.code === 'wrong_pin' || e.code === 'locked') retry(del)(e); else err(); });
      })));
    } else if (m.canRemoveMembers) {
      row.appendChild(quiet(twoStep(L.remove, fmt(L.sureRemove, p.name), function () {
        api('DELETE', 'household/members/' + p.userId).then(function () { var t = tokens(); delete t[p.userId]; saveTokens(t); editList(); }, err);
      })));
    }
    o.appendChild(row);
  }

  function signOutStored() {
    // 0.9.4: never while a profile is set aside for the picker (its token would be signed out with the rest).
    if (lsGet('household.away')) return;
    try {
      Object.keys(localStorage).filter(function (k) { return k.indexOf('household.tokens.') === 0; }).forEach(function (k) {
        var t = lsGet(k) || {};
        Object.keys(t).forEach(function (u) {
          if (t[u] && t[u].t) fetch(ApiClient.getUrl('Sessions/Logout'), { method: 'POST', headers: { Authorization: 'MediaBrowser Client="Jellyfin Web", Device="Web", DeviceId="' + ApiClient.deviceId() + '", Version="household", Token="' + t[u].t + '"' } }).catch(function () {});
        });
      });
      // 0.9.1 (owner, iPhone): household.gate stays, so the next sign-in is covered too (it names no one).
      Object.keys(localStorage).filter(function (k) { return k.indexOf('household.') === 0 && k !== 'household.gate'; }).forEach(function (k) { localStorage.removeItem(k); });
    } catch (e) { /* ignore */ }
  }

  // ---------------------------------------------------------------- small toast
  function toastMsg(text) {
    addStyle();
    var t = el('div', { class: 'hh-toast', text: text, style: { position: 'fixed', left: '50%', bottom: '40px', transform: 'translateX(-50%)', background: '#222', color: '#fff', padding: '.7em 1.4em', borderRadius: '8px', zIndex: '100001' } });
    document.body.appendChild(t); setTimeout(function () { t.remove(); }, 2600);
  }

  // ---------------------------------------------------------------- "Switch profile" above Sign Out
  var SWITCH_ICON = 'M12 12c2.21 0 4-1.79 4-4s-1.79-4-4-4-4 1.79-4 4 1.79 4 4 4m0 2c-2.67 0-8 1.34-8 4v2h16v-2c0-2.66-5.33-4-8-4m8-6h-2v2h2v2l3-3-3-3zM2 9l3 3V10h2V8H5V6z';
  function mountMenu() {
    if (!open && !inHousehold) return;   // not open to everyone yet: only existing members see it
    document.querySelectorAll('[role=menu]').forEach(function (menu) {
      if (menu.querySelector('.hh-menu')) return;
      var icon = menu.querySelector('[data-testid="LogoutIcon"]');
      var so = icon && icon.closest('li,a');
      if (!so) return;
      var item = so.cloneNode(true);
      item.classList.add('hh-menu');
      var path = item.querySelector('svg path'); if (path) path.setAttribute('d', SWITCH_ICON);
      var svg = item.querySelector('svg'); if (svg) svg.setAttribute('data-testid', 'SwitchAccountIcon');
      var txt = item.querySelector('.MuiListItemText-primary') || item; txt.textContent = L.switchProfile;
      item.addEventListener('click', function (ev) {
        ev.preventDefault(); ev.stopPropagation();
        closeMenus();
        if (inHousehold) enterAway(); else showPicker();
      });
      so.parentNode.insertBefore(item, so);
    });
  }

  // ---------------------------------------------------------------- start
  var remHours = 24, enabled = null, started = false, open = false, inHousehold = false, hadToken = false;

  // 0.7.13 (owner, Dec 2 2026): on load the last profile's home showed for a moment before the picker (even a PIN profile's).
  // household/features + household/me take two round trips while jellyfin-web already draws Home. So the browser remembers
  // which servers need the picker ("gate": a household with several profiles) and covers the page at once, synchronously,
  // when the remembered pick has run out. The cover goes when the picker opens or the server says no picker is needed.
  var cover = null;
  function gates() { return lsGet('household.gate') || {}; }
  function setGate(on) {
    var g = gates(), id = sid();
    if (on) g[id] = { h: remHours }; else delete g[id];
    lsSet('household.gate', Object.keys(g).length ? g : null);
  }
  function uncover() {
    try { document.documentElement.classList.remove('hh-gate'); } catch (e) { /* ignore */ }   // the <head> gate (0.7.14)
    if (cover) { var c = cover; cover = null; c.remove(); }
  }
  function needGate() {
    if (away()) return true;
    if (/^#\/(login|selectserver|startup)/.test(location.hash) || /^#\/household\/join/.test(location.hash)) return false;
    var g = gates(), creds = lsGet('jellyfin_credentials') || { Servers: [] };
    return (creds.Servers || []).some(function (srv) {
      if (!srv || !srv.Id || !srv.AccessToken || !srv.UserId || !g[srv.Id]) return false;
      var pk = lsGet('household.pick.' + srv.Id), h = typeof g[srv.Id].h === 'number' ? g[srv.Id].h : 24;
      return !(pk && pk.u === String(srv.UserId).replace(/-/g, '') && Date.now() - pk.at < h * 3600e3);
    });
  }
  // 0.9.1 (owner: "I can still see the library for a bit" on the iPhone): Jellyfin's own sign-in form goes to Home with
  // history.pushState, no reload, so the <head> gate never runs. Cover the page the moment the address leaves the sign-in page.
  (function coverOnSignIn() {
    var was = /^#\/(login|selectserver|startup)/.test(location.hash);
    function check() {
      var now = /^#\/(login|selectserver|startup)/.test(location.hash);
      if (was && !now) {
        // the credentials may be written just after the navigation: look again for a moment
        var test = function () {
          try { if (!started && !document.documentElement.classList.contains('hh-gate') && needGate()) { document.documentElement.classList.add('hh-gate'); setTimeout(uncover, 12000); } } catch (e) { /* storage off */ }
        };
        test();   // at once, before the new page paints
        [30, 120, 300].forEach(function (ms) { setTimeout(test, ms); });
      }
      was = now;
    }
    ['pushState', 'replaceState'].forEach(function (m) {
      var orig = history[m];
      history[m] = function () { var r = orig.apply(this, arguments); try { check(); } catch (e) { /* ignore */ } return r; };
    });
    window.addEventListener('hashchange', check);
  })();
  (function earlyCover() {
    try {
      if (!needGate()) return;
      cover = document.createElement('div');
      cover.className = 'hh-cover';
      cover.setAttribute('aria-hidden', 'true');
      cover.style.cssText = 'position:fixed;inset:0;z-index:99999;background:radial-gradient(ellipse at top,#1a1a20 0%,#0b0b0d 60%)';
      (document.body || document.documentElement).appendChild(cover);
      setTimeout(uncover, 12000);   // never leave a blank page if the server can't be reached
    } catch (e) { /* storage off: no cover */ }
  })();

  function pickValid() { var pk = pick(); return !!(pk && pk.u === curId() && Date.now() - pk.at < remHours * 3600e3); }

  function onSignedIn() {
    var cur = curId();
    remember(cur, curToken());   // so switching back to this profile needs nothing
    var pendingJoin = null; try { pendingJoin = sessionStorage.getItem('household.join'); sessionStorage.removeItem('household.join'); } catch (e) { /* ignore */ }
    if (pendingJoin) { join({ token: pendingJoin }); return; }
    me().then(function (m) {
      inHousehold = !!m.household;
      setGate(!!(m.household && m.profiles.length > 1));
      if (m.household && m.profiles.length > 1 && (!pickValid() || away())) showPicker().then(null, uncover);
      else if (restoreAway()) return;
      else if ((m.invites || []).length) showPicker().then(null, uncover);
      else uncover();
    }, function (e) {
      if (away()) {
        if (e && e.status === 401) { clearAway(); uncover(); return; }   // that token was signed out elsewhere
        restoreAway(true); return;
      }
      uncover();
    });
  }

  function tick() {
    // An invite link: #/household/join?t=<token> (the token never leaves the browser in a URL request).
    var jm = /^#\/household\/join\?t=([A-Za-z0-9_\-]+)/.exec(location.hash);
    if (jm) { try { sessionStorage.setItem('household.join', jm[1]); } catch (e) { /* ignore */ } history.replaceState(null, '', location.pathname + '#/home'); started = false; }
    if (window.ApiClient && ApiClient.accessToken && ApiClient.accessToken()) hadToken = true;
    var aw = window.ApiClient && ApiClient.serverId && away();
    if (aw && ApiClient.accessToken && ApiClient.accessToken()) { clearAway(); aw = null; }   // signed in some other way meanwhile
    if (!aw && (/^#\/(login|selectserver|startup)/.test(location.hash) || !ready())) {
      // Jellyfin's Sign Out signs out every profile this browser opened (owner: one browser, several accounts).
      if (/^#\/login/.test(location.hash) && window.ApiClient && ApiClient.serverId && ApiClient.serverId() && !ApiClient.accessToken() && !lsGet('household.away') && hadToken) { hadToken = false; signOutStored(); }   // 0.9.5: only right after a real Sign Out here
      if (/^#\/(login|selectserver|startup)/.test(location.hash)) uncover();
      started = false; return;
    }
    if (enabled === null) {
      enabled = false;
      fetch(ApiClient.getUrl('household/features')).then(function (r) { return r.ok ? r.json() : null; }).then(function (f) {
        if (f && (f.features || []).indexOf('household') >= 0) { enabled = true; open = !!f.open; remHours = typeof f.rememberHours === 'number' ? f.rememberHours : 24; tick(); }
        else if (!restoreAway(true)) uncover();   // the plugin is off: give the set-aside profile back
      }, function () { if (!restoreAway(true)) uncover(); });
      return;
    }
    if (!enabled) return;
    mountMenu();
    if (!started) { started = true; onSignedIn(); }
  }
  var queued = false;
  new MutationObserver(function () {
    if (!enabled || queued) return;
    queued = true;
    requestAnimationFrame(function () { queued = false; mountMenu(); });
  }).observe(document.body, { childList: true, subtree: true });
  window.addEventListener('hashchange', tick);
  setInterval(tick, 1000);
  tick();
})();
