const $ = s => document.querySelector(s);
const box = $('#compose textarea'), log = $('#log'), dlg = $('#dialog');
const channel = $('meta[name=channel]').content;
const requests = new Map();
const autoOpenChats = new Set();
let sequence = 0;
function post(type, id, data = {}) {
    window.external.sendMessage(JSON.stringify({channel, type, id, ...data}));
}
const offline = typeof window.external?.receiveMessage !== 'function';
if (!offline) window.external.receiveMessage(raw => {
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
    if (offline) return Promise.reject(Error('Для этой команды откройте Anya Assistant Desktop.'));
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
    navigate("voice"); loop(true);
    listen();
};
loop(false);
let sound = true;
const mic = $('#mic'), sphere = $('#sphere');
const show = message => $('#notice').textContent = message;
const icon = (button, name, label) => {
    button.classList.toggle('stop',name==='stop');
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
    mode('idle','Говорить',message);
    if (message && $('#voice').hidden) notify(message);
}
function element(tag, text) {
    const node = document.createElement(tag);
    node.textContent = text;
    return node;
}
const pages = [...document.querySelectorAll('nav button')];
const icons = [['Chat903','Chat'], ['Mic','Mic903'], ['Clock','Clock1113'], ['Gear','Gear1333']];
const asset = name => new URL('img'+name+'.svg', document.querySelector('script[src]').src).href;
function picture(name) {
    const img = document.createElement('img');
    img.src = asset(name);
    img.alt = '';
    return img;
}
function action(name, title, handle) {
    const b = element('button','');
    b.title = title;
    b.setAttribute('aria-label',title);
    if (name === 'Eq') {
        const eq = element('canvas','');
        eq.width = eq.height = 36;
        const glyph = picture('GraphicEq1'), mask = picture('GraphicEq');
        Promise.all([glyph.decode(),mask.decode()]).then(() => {
            const ctx = eq.getContext('2d');
            ctx.drawImage(glyph,0,0,36,36);
            ctx.globalCompositeOperation = 'destination-in';
            ctx.drawImage(mask,-6,-9.086,48,53.333);
        });
        b.append(eq);
    } else b.append(picture(name));
    b.onclick = handle;
    return b;
}
let started, timerId;
function navigate(page) {
    document.body.classList.remove('open');
    if (page !== 'voice' && document.body.dataset.view === 'voice') {
        loop(false);
        if (recording) recording(true);
    }
    document.body.dataset.view = page;
    $('.brand strong').textContent = page === 'chat' ? 'Anya assistant' : 'Ассистент';
    pages.forEach((button,i) => {
        const active = page === button.dataset.page;
        $('#'+button.dataset.page).hidden = !active;
        if (active) button.setAttribute('aria-current','page');
        else button.removeAttribute('aria-current');
        button.querySelector('img').src = asset(icons[i][Number(active)]);
    });
    if (page === 'chat') log.scrollTop = log.scrollHeight;
    if (page === 'history') renderHistory();
    clearInterval(timerId);
    if (page === 'voice') {
        started = Date.now();
        const tick = () => $('.meta time').textContent = new Date(Date.now()-started).toISOString().slice(14,19);
        tick();
        timerId = setInterval(tick,1000);
        $('#transcript').scrollTop = $('#transcript').scrollHeight;
    }
}
pages.forEach(button => button.onclick = () => navigate(button.dataset.page));
const pins = new Set();
const snippets = new Map();
const sample = [
    ['План поездки','Добавь места с вегетарианской едой','Сегодня, 9:30','Сегодня'],
    ['Ошибка в Python','KeyError при чтении JSON-файла','Сегодня, 8:12','Сегодня'],
    ['Письмо арендодателю','Вежливый отказ и продление договора','Вчера, 18:04','Вчера'],
    ['Идеи для подарка','Подарок сестре до 50 €','Ср, 20:15','На прошлой неделе'],
    ['Рабочие заметки','Итоги встречи и список задач на неделю','Пн, 14:20','На прошлой неделе'],
    ['Голосовой чат','Рецепт ужина из того, что есть дома','Вчера, 12:40','Вчера']
];
function openChat(chat) {
    navigate('chat');
    if (offline) {
        state.user.chat = chat;
        state.history = [];
        refresh(true);
    } else ask('/chat '+chat,true);
}
function renderHistory() {
    if (!state) return;
    const query = $('#search').value.toLowerCase().trim();
    const groups = new Map();
    const results = $('#results');
    results.replaceChildren();
    for (const chat of new Set([state.user.chat,...state.chats])) {
        const [,hint='',time='',group='Недавние'] = offline && sample.find(row=>row[0]===chat) || [];
        const description = markdownText(snippets.get(chat) || hint).replace(/\s+/g, ' ');
        if (!(chat+' '+description).toLowerCase().includes(query)) continue;
        const pinned = pins.has(chat);
        const key = pinned ? 'Закреплённые' : group;
        if (!groups.has(key)) groups.set(key,[]);
        const row = element('button','');
        row.className = 'entry'+(pinned?' pinned':'');
        const badge = element('i','');
        badge.className = 'badge';
        badge.append(picture(pinned?'Pin1113':chat==='Голосовой чат'?'Mic903':'Chat'));
        const label = element('span',description);
        label.prepend(element('b',chat));
        row.append(badge,label,element('time',time));
        row.onclick = () => openChat(chat);
        const entry = element('div','');
        entry.className = 'history-entry';
        const remove = action('Trash','Удаление недоступно через UiBridge',()=>{});
        remove.disabled = true;
        entry.append(row,remove);
        groups.get(key).push(entry);
    }
    for (const key of new Set(['Закреплённые','Сегодня','Вчера',...groups.keys()])) {
        if (groups.has(key)) results.append(element('h3',key),...groups.get(key));
    }
    if (!results.childElementCount) results.append(element('h3','Чаты не найдены'));
}
function renderPlugins() {
    const list = $('#plugins');
    list.replaceChildren();
    const names = {code:'Code',system:'System',web:'Web'};
    for (const id of new Set(state.tools.map(t=>t.split('.')[0]))) {
        const row = element('div',names[id] || id);
        const segment = element('div','');
        segment.className = 'segment';
        const details = element('button','Настройки');
        details.className = 'pink';
        details.onclick = () => dialog(names[id] || id, state.tools.filter(t=>t.split('.')[0]===id).join('\n')+
            '\n\nДля отключения измените enabled в plugin.json и перезапустите приложение.',[],null);
        const on = element('span','ON');
        on.className = 'on';
        const off = element('span','OFF');
        if (offline) {
            const toggle = enabled => {
                off.classList.toggle('on',!enabled);
                on.classList.toggle('on',enabled);
            };
            toggle(id !== 'system');
            off.onclick = () => toggle(false);
            on.onclick = () => toggle(true);
            segment.append(off);
        }
        if (offline && id === 'web') details.hidden = true;
        segment.prepend(details);
        segment.append(on);
        row.append(segment);
        list.append(row);
    }
}
function transcript(text, mine) {
    const line = element('div');
    line.className = 'md';
    renderMarkdownInto(line, text);
    $('#lines').append(element('small',mine?'Вы':'Ассистент'),line);
    $('#transcript').scrollTop = $('#transcript').scrollHeight;
    return line;
}
function notify(text) {
    const output = $('output');
    output.textContent = text;
    output.hidden = false;
    clearTimeout(notify.timeout);
    notify.timeout = setTimeout(()=>output.hidden=true,3200);
}
async function copy(text) {
    try { await navigator.clipboard.writeText(text); notify('Скопировано'); }
    catch { await dialog('Скопируйте текст',text,[],null); }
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
function markdownText(value) {
    const rendered = document.createElement('div');
    renderMarkdownInto(rendered, value);
    for (const br of rendered.querySelectorAll('br')) br.replaceWith('\n');
    for (const cell of rendered.querySelectorAll('th,td')) cell.append(' ');
    for (const block of rendered.querySelectorAll('li,p,pre,blockquote,tr,h1,h2,h3,h4,h5,h6')) block.append('\n');
    return rendered.textContent.trim();
}
function bubble(text, mine, actions = []) {
    const node = document.createElement('article');
    if (mine) node.className = 'mine';
    else node.append(Object.assign(element('span',''),{className:'logo'}));
    const line = transcript(text,mine);
    const question = $('#messages .mine:last-of-type')?.dataset.question;
    if (mine) node.dataset.question = text;
    const content = document.createElement('div');
    content.className = 'md';
    node.append(content);
    $('#messages').append(node);
    const update = value => {
        renderMarkdownInto(content, value);
        line.replaceChildren(...Array.from(content.childNodes, child => child.cloneNode(true)));
        $('#transcript').scrollTop = $('#transcript').scrollHeight;
        log.scrollTop = log.scrollHeight;
    };
    const finish = (value, tools) => {
        if (tools?.length) node.append(element('small',tools.join(' · ')));
        if (!mine) {
            const actions = element('div','');
            actions.className = 'row';
            actions.append(action('Copy1','Копировать',()=>copy(value)),
                action('Redo','Вернуть запрос в поле ввода',()=>{ if (question) {box.value=question;box.focus();} }),
                action('Eq','Озвучить',()=>{
                    if (recording || controller) return;
                    stopOutput(); speak(value);
                }));
            node.append(actions);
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
    text = markdownText(text);
    if (!text) { idle(); return; }
    const id=++generation;
    const ctx=context();
    mode('talk','Говорю');
    try {
        const sentences=text.match(/[^.!?…\n]+[.!?…]*/g) || [text];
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
    try { state.speaker = await api('selectVoice',{speaker:speaker.value}); await refresh(); }
    catch (e) { speaker.value = state.speaker; await dialog('Голос Ани',e.message,[],null); }
    finally { speaker.disabled = $('#demo').disabled = false; }
};
$('#demo').onclick = () => {
    if (controller || recording || !state) return;
    loop(false); stopOutput(); navigate("voice");
    speak('Привет! Я Аня. У меня для тебя кое-что есть. Хочешь послушать? Тогда давай начнём!');
};
$('#autoOpen').onclick = () => {
    if (!state || controller || recording || offline) return;
    const chat = state.user.chat;
    if (!autoOpenChats.delete(chat)) autoOpenChats.add(chat);
    $('#autoOpen').setAttribute('aria-pressed', String(autoOpenChats.has(chat)));
    notify(autoOpenChats.has(chat) ? 'Приложения и сайты из сохранённых команд откроются без подтверждения в этом чате.' : 'Подтверждение открытия включено.');
};
async function refresh(history = false) {
    if (!offline) state = await api('state');
    $('#voices').hidden = !state.neural;
    speaker.value = state.speaker;
    $('#voiceName').textContent = 'Голос: '+(speaker.selectedOptions[0]?.textContent || 'Системный')+' • Русский';
    $('#title').textContent = state.user.chat;
    $('#autoOpen').setAttribute('aria-pressed', String(autoOpenChats.has(state.user.chat)));
    $('#status').textContent = [state.mode,state.model].filter(Boolean).join(' · ');
    if (![...$('#mode').options].some(o=>o.value===state.mode)) $('#mode').add(new Option(state.mode));
    $('#mode').value = state.mode;
    $('#pin').setAttribute('aria-pressed',String(pins.has(state.user.chat)));
    $('#undo').hidden = !state.undoPath;
    $('#undo').title = state.undoPath || 'Нет правок в этом сеансе';
    if (!state.voice && !offline) show('Голосовая модель не установлена. Доступен ввод с клавиатуры.');
    const chats = [...new Set([state.user.chat,...state.chats,...(offline?[]:['Основной'])])];
    $('#recent').replaceChildren(...chats.slice(0,offline?5:50).map(chat => {
        const b = element('button',chat);
        if (chat === state.user.chat) b.className = 'active';
        b.onclick = () => openChat(chat);
        return b;
    }));
    renderPlugins();
    if (history) {
        $('#messages').replaceChildren();
        $('#lines').replaceChildren();
        for (const item of state.history) { bubble(item.question,true); bubble(item.answer,false); }
    }
    if (state.history.length) snippets.set(state.user.chat,state.history.at(-1).question);
    if (!$('#history').hidden) renderHistory();
    $('#suggestions').replaceChildren(...['/commands', '/search query ', 'Составь план поездки'].map(text => {
        const button = element('button',text);
        if (text === '/commands') button.textContent = 'Мои команды';
        if (text === '/search query ') button.textContent = 'Поиск в интернете';
        button.onclick = () => { box.value=text; box.focus(); };
        return button;
    }));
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
    if (offline) { notify('Для отправки откройте Anya Assistant Desktop.'); return; }
    if (controller || !text.trim() || recording || dlg.open) return;
    if (!spoken) loop(false);
    stopOutput();
    controller = new AbortController();
    const signal=controller.signal, start=Date.now();
    let partial='', current, answer='', problem='';
    if (!silent) {
        context(); box.value=''; bubble(text,true);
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
        const result=await api('ask',{text, autoOpen:autoOpenChats.has(state.user.chat)},signal,(kind,chunk)=>{
            if (kind !== 'delta') return;
            if (!partial) { current=bubble('',false); mode('thinking','Отвечаю…'); }
            partial+=chunk;
            current.update(partial);
        });
        if(!silent) {
            answer=result.text;
            if(current) current.finish(answer,result.actions);
            else bubble(answer,false,result.actions);
            snippets.set(state.user.chat,text);
        }
        if(silent) await refresh(text.startsWith('/chat '));
        else refresh().catch(()=>{});
    } catch(e) {
        problem=e.name==='AbortError'?'Запрос остановлен':e.message;
        if (!silent) bubble(problem,false);
    } finally {
        clearInterval(timer); controller=null; icon($('#send'),'send','Отправить');
        if(!$('#chat').hidden) box.focus();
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
        notify(saved.text || '');
        await refresh();
    } catch(err) {
        e.target.value=state.mode;
        notify(err.message);
    } finally { e.target.disabled=false; }
};
$('#audioSettings').onclick = () => $('#audioPanel').showModal();
$('#closeAudio').onclick = () => $('#audioPanel').close();
for (const id of ['demo','loop']) $('#'+id).addEventListener('click',()=>$('#audioPanel').close(),true);
$('#menu').onclick = () => document.body.classList.toggle('open');
document.addEventListener('click', e => {
    if (!e.target.closest('aside,#menu')) document.body.classList.remove('open');
});
$('#keyboard').onclick = () => { navigate('chat'); box.focus(); };
$('#dictate').onclick = () => { navigate('voice'); listen(); };
$('#end').onclick = () => { endLoop(); navigate('chat'); };
$('#captions').onclick = () => {
    const panel = $('#transcript');
    panel.hidden = !panel.hidden;
    $('#captions').setAttribute('aria-pressed',String(!panel.hidden));
};
$('#undo').onclick = () => { navigate('chat'); ask('/undo'); };
$('#search').oninput = renderHistory;
$('#create').onclick = () => $('#new').click();
$('#pin').onclick = () => {
    if (!state) return;
    const chat = state.user.chat;
    if (pins.has(chat)) pins.delete(chat); else pins.add(chat);
    $('#pin').setAttribute('aria-pressed',String(pins.has(chat)));
    notify(pins.has(chat)?'Чат закреплён до закрытия приложения':'Чат откреплён');
};
$('#share').onclick = () => copy($('#messages').innerText);
$('#export').onclick = () => copy([...document.querySelectorAll('#messages article')]
    .map(node => (node.classList.contains('mine')?'Вы: ':'Ассистент: ')+node.textContent).join('\n\n'));
$('#attach').onclick = () => $('#file').click();
$('#file').onchange = async e => {
    const file = e.target.files[0];
    e.target.value = '';
    if (!file) return;
    if (file.size > box.maxLength*4) return notify('Файл слишком большой');
    const text = await file.text();
    if (box.value.length+text.length > box.maxLength || text.includes('\0')) return notify('Нужен текст до 4096 символов');
    box.setRangeText(text,box.selectionStart,box.selectionEnd,'end');
    box.focus();
};
document.querySelectorAll('.panel').forEach((panel,i) => {
    const button = element('button',panel.dataset.name || panel.querySelector('h2').textContent);
    if (!i) button.className = 'active';
    button.onclick = () => {
        $('#tabs .active').classList.remove('active');
        button.classList.add('active');
        panel.scrollIntoView({block:'start'});
    };
    $('#tabs').append(button);
});
document.onkeydown = e => {
    if (dlg.open || $('#audioPanel').open || $('#commandEditor').open) return;
    if (e.key==='Escape') {
        document.body.classList.remove('open');
        endLoop();
        if (document.body.dataset.view!=='chat') navigate('chat');
    }
    if (!e.ctrlKey) return;
    if (e.code==='KeyN') $('#new').click();
    else if (e.code==='KeyK') { navigate('history'); $('#search').focus(); }
    else if (pages[+e.key-1]) pages[+e.key-1].click();
    else return;
    e.preventDefault();
};
$('#new').onclick = async () => {
    const result = await dialog('Новый чат','Можно открыть существующий чат по имени.',[['Название','',64]],'Открыть');
    if (result?.[0]) { openChat(result[0]); }
};
$('#searchSettings').onclick = async () => {
    if (!state || controller || recording || offline) return;
    const providers = state.searchProviders || [];
    if (!providers.length) { notify('Плагин веб-поиска недоступен.'); return; }
    const settings = state.search || {};
    const fields = await dialog('Веб-поиск', 'Для поиска в чате введите /search query и запрос.', [
        ['Провайдер', settings.provider || providers[0], 32, providers],
        ['Адрес SearXNG или JSON API для custom', settings.endpoint, 500, 'input', 'https://example.org/api/search']
    ]);
    if (!fields) return;
    try {
        const [provider, endpoint] = fields;
        if (provider.length > 256) { notify('Слишком длинное имя провайдера.'); return; }
        const reply = await api('search', { provider, endpoint });
        notify(reply.text);
        await refresh();
    } catch (error) { notify(error.message); }
};
$('#prefs').onclick = async () => {
    if (!state || controller || recording) return;
    loop(false);
    const cloud = state.cloud || {provider:'openai',endpoint:'',model:'',hasKey:false};
    const result = await dialog('Память, профиль и облако','Профиль и история чатов хранятся на вашем ПК. Несекретные настройки облака сохраняются в cloud.json, ключ API — в диспетчере учётных данных Windows.',[
        ['Как к вам обращаться',state.user.name,60],['Что Ане стоит помнить',state.user.preferences,500],
        ['Облачный провайдер',cloud.provider,32,['openai','openrouter','custom']],
        ['Модель облака',cloud.model,200,'input','openrouter: openai/gpt-4o-mini'],
        ['Адрес API (необязательно; для custom обязателен)',cloud.endpoint,500,'input','https://openrouter.ai/api/v1/chat/completions'],
        ['Ключ API (оставьте пустым, чтобы не менять)', '',512,'password',cloud.hasKey?'Ключ сохранён':'Вставьте ключ API']]);
    if (!result) return;
    await ask('/name ' + result[0],true); await ask('/memory ' + result[1],true);
    const [provider, model, endpoint, key] = result.slice(2);
    const changed = !state.cloud || provider !== cloud.provider || model !== (cloud.model || '')
        || endpoint !== (cloud.endpoint || '') || key.length > 0;
    if (changed) {
        try {
            const saved = await api('cloud',{provider, endpoint, model, key});
            notify(saved.text);
        } catch (e) { notify(e.message); }
    }
    if (changed) await refresh();
};
$('#tools').onclick = () => state && dialog('Инструменты','Рабочая папка\n'+state.workspace+'\n\n'+state.tools.join('\n')+'\n\nДля записи введите /write заметка.txt текст. Веб-запросы обращаются к внешним сайтам.',[],null);
async function listen() {
    if (controller) { loop(false); controller.abort(); return; }
    if (recording) { recording(false); return; }
    if (document.body.dataset.mode==='talk') { loop(false); stopOutput(); idle(); return; }
    if (document.body.dataset.mode==='request') {generation++;loop(false);idle();return;}
    if (document.body.dataset.mode!=='idle') return;
    if (!state?.voice) { idle('Голосовая модель не загружена. Используйте клавиатуру.'); return; }
    context(); stopOutput();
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
if (offline) {
    $('#commandSettings').disabled = true;
    $('#prefs small').textContent = 'Помнить факты о вас между чатами';
    $('#prefs span').className = 'switch';
    $('#prefs').setAttribute('aria-pressed','true');
    $('#prefs').onclick = () => $('#prefs').setAttribute('aria-pressed',String($('#prefs').getAttribute('aria-pressed')!=='true'));
    $('#audioSettings span').textContent = 'Встроенный';
    // Только для просмотра HTML без Photino.
    state = {user:{chat:'План поездки',name:'',preferences:''},chats:sample.map(row=>row[0]),
        tools:['code.write_file','system.open_app','web.search'],history:[],speaker:'kseniya',neural:true,
        mode:'CommandOnly',model:'',workspace:'Демонстрация'};
    pins.add('Рабочие заметки');
    refresh(true);
    bubble('Составь план на 3 дня в Лиссабоне. Бюджет — 400 €.',true);
    bubble('Маршрут на три дня в Лиссабоне\n\n1. Алфама и замок Святого Георгия\n2. Белен и набережная Тежу\n3. Синтра и мыс Рока',false);
    const card = element('div','На жильё, питание и транспорт');
    card.className = 'card';
    card.prepend(element('strong','Бюджет — 400 €'),document.createElement('br'));
    $('.md').append(card);
    bubble('Добавь места с вегетарианской едой.',true);
    $('#lines').replaceChildren();
    transcript('Какая завтра погода во Франкфурте?',true);
    transcript('Завтра +6 °C, облачно, днём возможен дождь.',false);
    transcript('Нужен ли зонт?',true);
    transcript('Да. Возьмите зонт на вечер.',false);
    $('#phase').textContent='Слушаю';
    $('#voiceName').textContent='Голос: Лето • Русский';
} else {
    refresh(true).then(()=>post('ready',++sequence)).catch(e=>idle(e.message));
}
