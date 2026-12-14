const $ = s => document.querySelector(s);
const box = $('#compose textarea'), log = $('#log'), dlg = $('dialog');
const channel = $('meta[name=channel]').content;
const requests = new Map();
let sequence = 0;
function post(type, id, data = {}) {
    window.external.sendMessage(JSON.stringify({channel, type, id, ...data}));
}
window.external.receiveMessage(raw => {
    const {id, type, data} = JSON.parse(raw);
    const request = requests.get(id);
    if (!request) return;
    if (type === 'reply' || type === 'error') {
        requests.delete(id);
        if (type === 'error') request.reject(Error(data));
        else request.resolve(data);
    } else if (type === 'confirm') {
        dialog('Подтвердите действие',data.prompt,[],'Разрешить').then(result => {
            if (requests.has(id)) post('decision', id, {key:data.key, allow:!!result});
        });
    } else request.event(type, data);
});
function api(type, data = {}, signal, event = () => {}, id = ++sequence) {
    return new Promise((resolve,reject) => {
        requests.set(id,{resolve,reject,event});
        signal?.addEventListener('abort',() => {
            if (requests.has(id)) post('cancel', id);
        },{once:true});
        post(type,id,data);
    });
}
for (const name of ['dragover','drop']) document.addEventListener(name,e=>e.preventDefault());
document.addEventListener('click',e=>{if(e.target.closest('a')) e.preventDefault();},true);
let state, controller, audio, output, recording, generation = 0;
let handsFree=false, nextListen;
const loopButton=$('#loop');
function loop(enabled) {
    clearTimeout(nextListen);
    handsFree=enabled;
    loopButton.setAttribute('aria-pressed',String(enabled));
    loopButton.title=enabled?'Выключить режим разговора':'После ответа снова включать микрофон';
    $('#loop span').textContent=enabled?'Завершить разговор':'Диалог без рук';
}
function endLoop() {
    loop(false);
    if(document.body.dataset.mode==='request'){generation++;idle();}
    if(recording) recording(true);
    if(controller) controller.abort();
    if(document.body.dataset.mode==='talk') { stopOutput(); idle(); }
}
loopButton.onclick=()=>{
    if(handsFree){endLoop();return;}
    if(document.body.dataset.mode!=='idle' || !state?.voice) return;
    loop(true);
    listen();
};
loop(false);
let sound = true;
const mic = $('#mic'), sphere = $('#sphere'), excerpt = $('#excerpt');
const show = message => $('#notice').textContent = message;
const icon = (button, name, label) => {
    button.querySelector('use').setAttribute('href','#i-'+name);
    button.title = label; button.setAttribute('aria-label',label);
};
function mode(value, title, subtitle='') {
    document.body.dataset.mode = value;
    $('#phase').textContent = title;
    show(subtitle);
    const idle = value === 'idle', label = idle ? 'Начать запись' : value === 'listen' ? 'Завершить фразу' : 'Остановить';
    icon(mic,idle?'mic':'stop',label);
    sphere.setAttribute('aria-label',label);
}
function idle(message='') {
    if (message) loop(false);
    mode('idle','Нажмите, чтобы говорить',message || (!excerpt.hidden ? '' : sound ? 'Ответ прозвучит после паузы' : 'Ответ появится на экране'));
}
function preview(text) {
    excerpt.hidden = !text;
    excerpt.textContent = text;
}
function element(tag, text) {
    const node = document.createElement(tag);
    node.textContent = text;
    return node;
}
function drawer(which) {
    if(which && handsFree) {loop(false);if(recording)recording(true);}
    $('aside').hidden = which !== 'menu';
    $('#drawer').hidden = which !== 'history';
    $('#shade').hidden = !which;
    log.scrollTop = log.scrollHeight;
}
function mdInline(text, parent) {
    let buffer = '';
    const flush = () => { if (buffer) { parent.append(document.createTextNode(buffer)); buffer = ''; } };
    let i = 0;
    while (i < text.length) {
        const ch = text[i];
        if (ch === '\\' && i + 1 < text.length && '*_`~[]()#'.includes(text[i + 1])) {
            buffer += text[i + 1]; i += 2; continue;
        }
        if (ch === '`') {
            const end = text.indexOf('`', i + 1);
            if (end > i) {
                flush(); parent.append(element('code', text.slice(i + 1, end)));
                i = end + 1; continue;
            }
        }
        if ((ch === '*' || ch === '_') && text[i + 1] === ch) {
            const marker = ch + ch;
            const end = text.indexOf(marker, i + 2);
            if (end > i + 1) {
                flush(); const strong = document.createElement('strong');
                mdInline(text.slice(i + 2, end), strong); parent.append(strong);
                i = end + 2; continue;
            }
        }
        if (ch === '~' && text[i + 1] === '~') {
            const end = text.indexOf('~~', i + 2);
            if (end > i + 1) {
                flush(); const del = document.createElement('del');
                mdInline(text.slice(i + 2, end), del); parent.append(del);
                i = end + 2; continue;
            }
        }
        if (ch === '*' || ch === '_') {
            const end = text.indexOf(ch, i + 1);
            if (end > i + 1) {
                flush(); const em = document.createElement('em');
                mdInline(text.slice(i + 1, end), em); parent.append(em);
                i = end + 1; continue;
            }
        }
        if (ch === '[') {
            const labelEnd = text.indexOf('](', i + 1);
            const urlEnd = labelEnd > 0 ? text.indexOf(')', labelEnd + 2) : -1;
            if (labelEnd > 0 && urlEnd > labelEnd + 2) {
                const label = text.slice(i + 1, labelEnd);
                const href = text.slice(labelEnd + 2, urlEnd);
                flush();
                if (/^https?:\/\//i.test(href)) {
                    const a = element('a', label);
                    a.href = href; a.title = href; a.target = '_blank'; a.rel = 'noopener noreferrer';
                    parent.append(a);
                } else parent.append(document.createTextNode(label));
                i = urlEnd + 1; continue;
            }
        }
        buffer += ch; i++;
    }
    flush();
}
function mdBlockStart(line) {
    const t = line.trim();
    return !t || /^```/.test(t) || /^#{1,6}\s/.test(t) || /^(\-{3,}|\*{3,}|_{3,})$/.test(t) ||
        /^>/.test(t) || /^\s*[-*+]\s+/.test(line) || /^\s*\d+[.)]\s+/.test(line);
}
function mdTableRow(line) {
    const t = line.trim();
    if (!t.includes('|')) return null;
    const inner = t.replace(/^\|/, '').replace(/\|$/, '');
    const cells = inner.split('|').map(cell => cell.trim());
    return cells.length >= 2 ? cells : null;
}
function mdTableSeparator(line) {
    const cells = mdTableRow(line);
    return !!cells && cells.every(cell => /^:?-{2,}:?$/.test(cell));
}
function mdIsTableStart(lines, index) {
    return index + 1 < lines.length && mdTableRow(lines[index]) && mdTableSeparator(lines[index + 1]);
}
function mdAppendLines(text, parent) {
    const lines = text.split('\n');
    for (let i = 0; i < lines.length; i++) {
        if (i) parent.append(document.createElement('br'));
        mdInline(lines[i], parent);
    }
}
function renderMarkdownInto(target, value) {
    target.replaceChildren();
    const lines = String(value ?? '').replace(/\r\n?/g, '\n').split('\n');
    let i = 0;
    while (i < lines.length) {
        const line = lines[i], trimmed = line.trim();
        if (!trimmed) { i++; continue; }
        if (trimmed.startsWith('```')) {
            i++;
            const code = [];
            while (i < lines.length && !lines[i].trim().startsWith('```')) code.push(lines[i++]);
            if (i < lines.length) i++;
            const pre = document.createElement('pre'), codeEl = document.createElement('code');
            const lang = trimmed.slice(3).trim();
            if (lang) codeEl.dataset.lang = lang;
            codeEl.textContent = code.join('\n');
            pre.append(codeEl); target.append(pre); continue;
        }
        const heading = line.match(/^(#{1,6})\s+(.*)$/);
        if (heading) {
            const h = document.createElement('h' + heading[1].length);
            mdInline(heading[2], h); target.append(h); i++; continue;
        }
        if (/^([-*_])\1{2,}$/.test(trimmed)) {
            target.append(document.createElement('hr')); i++; continue;
        }
        if (trimmed.startsWith('>')) {
            const quote = document.createElement('blockquote');
            const parts = [];
            while (i < lines.length && lines[i].trim().startsWith('>')) {
                parts.push(lines[i].trim().slice(1).trimStart()); i++;
            }
            mdAppendLines(parts.join('\n'), quote);
            target.append(quote); continue;
        }
        if (/^\s*[-*+]\s+/.test(line)) {
            const list = document.createElement('ul');
            while (i < lines.length && /^\s*[-*+]\s+/.test(lines[i])) {
                const item = document.createElement('li');
                mdInline(lines[i].replace(/^\s*[-*+]\s+/, ''), item);
                list.append(item); i++;
            }
            target.append(list); continue;
        }
        if (/^\s*\d+[.)]\s+/.test(line)) {
            const list = document.createElement('ol'), start = parseInt(line.trim(), 10);
            if (Number.isFinite(start) && start !== 1) list.start = start;
            while (i < lines.length && /^\s*\d+[.)]\s+/.test(lines[i])) {
                const item = document.createElement('li');
                mdInline(lines[i].replace(/^\s*\d+[.)]\s+/, ''), item);
                list.append(item); i++;
            }
            target.append(list); continue;
        }
        if (mdIsTableStart(lines, i)) {
            const headers = mdTableRow(lines[i]);
            i += 2;
            const wrap = document.createElement('div'); wrap.className = 'md-table-wrap';
            const table = document.createElement('table');
            const thead = document.createElement('thead'), headRow = document.createElement('tr');
            for (const cell of headers) {
                const th = document.createElement('th');
                mdInline(cell, th); headRow.append(th);
            }
            thead.append(headRow); table.append(thead);
            const tbody = document.createElement('tbody');
            while (i < lines.length && lines[i].trim() && lines[i].includes('|') && !mdBlockStart(lines[i])) {
                const cells = mdTableRow(lines[i]);
                if (!cells) break;
                const row = document.createElement('tr');
                for (let col = 0; col < headers.length; col++) {
                    const td = document.createElement('td');
                    mdInline(cells[col] ?? '', td); row.append(td);
                }
                tbody.append(row); i++;
            }
            table.append(tbody); wrap.append(table); target.append(wrap); continue;
        }
        const paragraph = document.createElement('p'), paraLines = [line];
        i++;
        while (i < lines.length && !mdBlockStart(lines[i]) && !mdIsTableStart(lines, i)) paraLines.push(lines[i++]);
        mdAppendLines(paraLines.join('\n'), paragraph);
        target.append(paragraph);
    }
}
function bubble(text, mine, actions = []) {
    const node = document.createElement('article');
    if (mine) node.className = 'mine';
    else node.append(element('strong','Аня'));
    const content = mine ? element('span', text) : document.createElement('div');
    if (!mine) content.className = 'md';
    node.append(content);
    $('#messages').append(node);
    const update = value => {
        if (mine) content.textContent = value;
        else renderMarkdownInto(content, value);
        log.scrollTop = log.scrollHeight;
    };
    const finish = (value, tools) => {
        if (tools?.length) node.append(element('small',tools.join(' · ')));
        if (!mine) {
            const play = element('button','▷  Озвучить');
            play.onclick = () => {
                if (recording || controller) return;
                drawer(); stopOutput(); preview(value); speak(value);
            };
            node.append(document.createElement('br'),play);
        }
        update(value);
    };
    if (text) finish(text,actions);
    return {update,finish};
}
function context() {
    if (!audio || audio.state === 'closed') audio=new AudioContext();
    if (audio.state === 'suspended') audio.resume();
    return audio;
}
function stopOutput() {
    generation++;
    if (output) { output.stop(); output.disconnect(); output=null; }
    window.speechSynthesis?.cancel();
    window.pulse(0);
}
async function speak(text) {
    const id=++generation;
    const ctx=context();
    mode('talk','Говорю');
    try {
        const sentences=text.replace(/[`*_#]/g,'').match(/[^.!?…\n]+[.!?…]*/g) || [text];
        const chunks=[];
        for (const sentence of sentences) {
            for (const piece of sentence.match(/[\s\S]{1,480}/g) || []) {
                if (chunks.length && chunks.at(-1).length + piece.length < 380) chunks[chunks.length-1]+=' '+piece;
                else chunks.push(piece);
            }
        }
        for(const chunk of chunks) {
            if(id!==generation) return;
            const clip=await api('speak',{text:chunk});
            if(id!==generation) return;
            if(clip.speaker==='windows' && state?.neural && state.speaker!=='windows')
                show('Нейроголос недоступен. Говорит Ирина.');
            const bytes=Uint8Array.from(atob(clip.audio),c=>c.charCodeAt(0));
            const pcm=new Int16Array(bytes.buffer);
            if(id!==generation) return;
            if(!pcm.length || ctx.state!=='running') throw Error();
            const buffer=ctx.createBuffer(1,pcm.length,clip.rate);
            buffer.getChannelData(0).set(Float32Array.from(pcm,x=>x/32768));
            const src=ctx.createBufferSource(), meter=ctx.createAnalyser(), wave=new Float32Array(512);
            src.buffer=buffer; meter.fftSize=512; src.connect(meter).connect(ctx.destination);
            output=src;
            function tick(){
                if (output!==src) return;
                meter.getFloatTimeDomainData(wave);
                pulse(Math.sqrt(wave.reduce((s,x)=>s+x*x,0)/wave.length)*7);
                requestAnimationFrame(tick);
            }
            await new Promise(done => { src.onended=done; src.start(); tick(); });
            meter.disconnect(); src.disconnect();
            if(output===src) output=null;
        }
        if(id===generation) readyToListen();
    } catch {
        if(id!==generation) return;
        const voice=window.speechSynthesis?.getVoices().find(v=>v.localService && v.lang.startsWith('ru'));
        if(!voice) { idle('Нет русского голоса Windows'); return; }
        const u=new SpeechSynthesisUtterance(text);
        u.voice=voice; u.lang='ru-RU'; u.rate=1.10; u.pitch=1.22; u.onboundary=()=>pulse(.85);
        u.onend=u.onerror=()=>{if(id===generation)readyToListen();};
        speechSynthesis.speak(u);
    }
}
function readyToListen() {
    idle();
    if (!handsFree) return;
    show('Микрофон включится после ответа');
    nextListen=setTimeout(()=>{
        if (handsFree && !document.hidden && !dlg.open && document.body.dataset.mode==='idle') listen();
        else loop(false);
    },650);
}
function volume() {
    icon($('#volume'),sound?'volume':'off',sound?'Выключить голос':'Включить голос');
    $('#volume').setAttribute('aria-pressed',String(sound));
}
$('#volume').onclick = () => {
    sound=!sound; volume();
    if(!sound && document.body.dataset.mode==='talk'){ stopOutput(); readyToListen(); }
    if(!controller && !recording && document.body.dataset.mode==='idle') show(sound?'Голос включён':'Только текст');
};
volume();
const speaker = $('#speaker');
speaker.onchange = async () => {
    if (!state || controller || recording) { speaker.value = state?.speaker; return; }
    speaker.disabled = $('#demo').disabled = true;
    try { state.speaker = await api('selectVoice',{speaker:speaker.value}); }
    catch (e) { speaker.value = state.speaker; await dialog('Голос Ани',e.message,[],null); }
    finally { speaker.disabled = $('#demo').disabled = false; }
};
$('#demo').onclick = () => {
    if (controller || recording || !state) return;
    loop(false); stopOutput(); drawer();
    speak('Привет! Я Аня. У меня для тебя кое-что есть. Хочешь послушать? Тогда давай начнём!');
};
async function refresh(history = false) {
    state = await api('state');
    $('#voices').hidden = !state.neural;
    $('#speaker').value = state.speaker;
    $('#title').textContent = state.user.chat;
    $('#status').textContent = [state.mode,state.model].filter(Boolean).join(' · ');
    if ($('#mode').value !== state.mode) $('#mode').value = state.mode;
    $('#undo').disabled = !state.undoPath;
    $('#undo').title = state.undoPath || 'Нет правок в этом сеансе';
    if (!state.voice) show('Голосовая модель не установлена. Доступен ввод с клавиатуры.');
    if (!state.voice) $('#mic').title = 'Не найдена локальная модель Vosk';
    const chats = [...new Set([state.user.chat,...state.chats,'Основной'])];
    $('nav').replaceChildren(...chats.map(chat => {
        const b = element('button',chat);
        if (chat === state.user.chat) b.className = 'active';
        b.onclick = () => { drawer(); ask('/chat ' + chat, true); };
        return b;
    }));
    if (history) {
        $('#messages').replaceChildren();
        preview('');
        for (const item of state.history) { bubble(item.question,true); bubble(item.answer,false); }
    }
}
function dialog(title, text, fields = [], submit = 'Сохранить') {
    if (dlg.open) return Promise.resolve(null);
    dlg.returnValue = '';
    $('#dialog h2').textContent = title;
    $('#body').replaceChildren(document.createTextNode(text));
    $('#accept').hidden = !submit;
    $('#accept').textContent = submit;
    const inputs = fields.map(field => {
        const [label, value, max, kind, placeholder] = field;
        let input;
        if (Array.isArray(kind)) {
            input = document.createElement('select');
            for (const option of kind) {
                const item = document.createElement('option');
                item.value = option; item.textContent = option;
                input.append(item);
            }
            input.value = value;
        } else {
            input = document.createElement(max > 100 && kind !== 'input' ? 'textarea' : 'input');
            if (kind === 'password') input.type = 'password';
            input.value = value ?? ''; input.maxLength = max;
            if (placeholder) input.placeholder = placeholder;
            if (input.tagName === 'TEXTAREA') input.rows = 5;
        }
        const caption = element('label', label);
        caption.append(input); $('#body').append(caption);
        return input;
    });
    dlg.showModal();
    return new Promise(resolve => dlg.onclose = () =>
        resolve(dlg.returnValue === 'yes' ? inputs.map(i => i.value.trim()) : null));
}
async function ask(text, silent=false, spoken=false) {
    if (controller || !text.trim() || recording || dlg.open) return;
    if (!spoken) loop(false);
    stopOutput();
    controller = new AbortController();
    const signal=controller.signal, start=Date.now();
    let partial='', current, answer='', problem='';
    if (!silent) {
        context(); box.value=''; bubble(text,true); preview(text);
        mode('thinking','Думаю…');
    }
    icon($('#send'),'stop','Остановить');
    const timer=setInterval(()=>{
        if (!silent && !partial && !dlg.open) {
            const secs=Math.floor((Date.now()-start)/1000);
            mode('thinking','Думаю…',secs+' с'+(secs>5?' · Нажмите квадрат для остановки':''));
        }
    },1000);
    try {
        const result=await api('ask',{text},signal,(kind,chunk)=>{
            if (kind !== 'delta') return;
            if (!partial) { current=bubble('',false); mode('thinking','Отвечаю…'); }
            partial+=chunk;
            current.update(partial);
            preview(partial.slice(-150));
        });
        if(!silent) {
            answer=result.text;
            if(current) current.finish(answer,result.actions);
            else bubble(answer,false,result.actions);
            preview(answer);
        }
        if(silent) await refresh(text.startsWith('/chat '));
        else refresh().catch(()=>{});
    } catch(e) {
        problem=e.name==='AbortError'?'Запрос остановлен':e.message;
        if (!silent) bubble(problem,false);
    } finally {
        clearInterval(timer); controller=null; icon($('#send'),'send','Отправить');
        if(!$('#drawer').hidden) box.focus();
    }
    if (answer && sound && (spoken || !text.startsWith('/'))) await speak(answer);
    else if (spoken && !problem) readyToListen();
    else idle(problem);
}
$('#compose').onsubmit=e=>{e.preventDefault();ask(box.value);};
$('#send').onclick=e=>{if(controller){e.preventDefault();controller.abort();}};
box.onkeydown=e=>{if(e.key==='Enter'&&!e.shiftKey&&!e.isComposing){e.preventDefault();ask(box.value);}};
$('#mode').onchange=async e=>{
    if(!state || controller || recording) { e.target.value=state?.mode || 'CommandOnly'; return; }
    const desired=e.target.value;
    if(desired===state.mode) return;
    e.target.disabled=true;
    try {
        const saved=await api('mode',{mode:desired});
        show(saved.text || '');
        await refresh();
    } catch(err) {
        e.target.value=state.mode;
        show(err.message);
    } finally { e.target.disabled=false; }
};
$('#menu').onclick=()=>drawer('menu');
$('#title').onclick=$('#transcript').onclick=excerpt.onclick=()=>drawer('history');
$('#keyboard').onclick=()=>{drawer('history');box.focus();};
$('#shade').onclick=$('#hide').onclick=$('#dismiss').onclick=()=>drawer();
$('#undo').onclick=()=>{drawer();ask('/undo');};
document.onkeydown=e=>{if(e.key==='Escape'&&!dlg.open){loop(false);drawer(); if(recording) recording(true); else if(controller)controller.abort(); else {stopOutput();idle();}}};
$('#new').onclick = async () => {
    const result = await dialog('Новый чат','Можно открыть существующий чат по имени.',[['Название','',64]],'Открыть');
    if (result?.[0]) { drawer(); await ask('/chat ' + result[0],true); }
};
$('#prefs').onclick = async () => {
    if (!state || controller || recording) return;
    loop(false);
    const cloud = state.cloud || {provider:'openai',endpoint:'',model:'',hasKey:false};
    const search = state.search || {provider:'google',endpoint:''};
    const result = await dialog('Память, профиль и облако','Профиль и история чатов хранятся на вашем ПК. Несекретные настройки облака сохраняются в cloud.json, ключ API — в диспетчере учётных данных Windows. Провайдер поиска сохраняется в search.json.',[
        ['Как к вам обращаться',state.user.name,60],['Что Ане стоит помнить',state.user.preferences,500],
        ['Облачный провайдер',cloud.provider,32,['openai','openrouter','custom']],
        ['Модель облака',cloud.model,200,'input','openrouter: openai/gpt-4o-mini'],
        ['Адрес API (необязательно; для custom обязателен)',cloud.endpoint,500,'input','https://openrouter.ai/api/v1/chat/completions'],
        ['Ключ API (оставьте пустым, чтобы не менять)', '',512,'password',cloud.hasKey?'Ключ сохранён':'Вставьте ключ API'],
        ['Провайдер поиска',search.provider,32,['google','bing','searxng']],
        ['Адрес SearXNG (для Google и Bing не нужен)',search.endpoint||'',500,'input','https://searx.example.com']]);
    if (!result) return;
    await ask('/name ' + result[0],true); await ask('/memory ' + result[1],true);
    const [provider, model, endpoint, key, searchProvider, searchEndpoint] = result.slice(2);
    const changed = !state.cloud || provider !== cloud.provider || model !== (cloud.model || '')
        || endpoint !== (cloud.endpoint || '') || key.length > 0;
    if (changed) {
        try {
            const saved = await api('cloud',{provider, endpoint, model, key});
            show(saved.text);
        } catch (e) { show(e.message); }
    }
    const searchChanged = !state.search || searchProvider !== (search.provider || 'google')
        || (searchEndpoint || '') !== (search.endpoint || '');
    if (searchChanged) {
        try {
            const saved = await api('search',{provider:searchProvider, endpoint:searchEndpoint});
            show(saved.text);
        } catch (e) { show(e.message); }
    }
    if (changed || searchChanged) await refresh();
};
$('#tools').onclick = () => state && dialog('Инструменты','Рабочая папка\n'+state.workspace+'\n\n'+state.tools.join('\n')+'\n\nДля записи введите /write заметка.txt текст. Веб-запросы обращаются к внешним сайтам.',[],null);
async function listen() {
    if (controller) { loop(false); controller.abort(); return; }
    if (recording) { recording(false); return; }
    if (document.body.dataset.mode==='talk') { loop(false); stopOutput(); idle(); return; }
    if (document.body.dataset.mode==='request') {generation++;loop(false);idle();return;}
    if (document.body.dataset.mode!=='idle') return;
    if (!state?.voice) { idle('Голосовая модель не загружена. Используйте клавиатуру.'); return; }
    context(); stopOutput(); drawer(); preview('');
    mode('listen','Слушаю','После паузы отправлю фразу · Esc — отмена');
    const capture = new AbortController();
    const id = ++sequence;
    recording = cancel => cancel ? capture.abort() : post('stop', id);
    let words;
    try {
        const result=await api('voice',{},capture.signal,(kind,value)=>{
            if(kind==='level') pulse(value*9);
            if(kind==='recognizing') mode('thinking','Распознаю речь…');
        },id);
        words=result.text;
    } catch(e) {
        idle(capture.signal.aborted?'Запись отменена':'Проверьте микрофон и доступ к нему в Windows.');
        return;
    } finally { recording=null; pulse(0); }
    if(capture.signal.aborted){idle('Запись отменена');return;}
    if(!words?.trim()){idle('Не расслышала. Попробуйте ещё раз.');return;}
    await ask(words,false,true);
}
sphere.onclick=mic.onclick=listen;
document.addEventListener('visibilitychange',()=>{if(document.hidden){loop(false);if(recording)recording(true);}});
window.speechSynthesis?.getVoices();
idle();
refresh(true).then(()=>post("ready",++sequence)).catch(e=>idle(e.message));
