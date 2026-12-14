const $ = s => document.querySelector(s);
const box = $('#compose textarea'), log = $('#log'), dlg = $('dialog');
const api = async (path, data, signal) => {
    const audio = data instanceof Int16Array;
    const r = await fetch('/api/' + path, {
        headers: {'X-Anya':'studio', 'Content-Type':audio?'application/octet-stream':'application/json'},
        method:data ? 'POST' : 'GET', body:audio ? data : JSON.stringify(data), signal
    });
    if (!r.ok) throw Error('Не удалось выполнить запрос. Проверьте подключение к Ане.');
    return r;
};
let state, controller, audio, output, recording, loading, polling, generation = 0;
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
let sound = localStorage.getItem('sound') !== 'off';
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
function bubble(text, mine, actions = []) {
    const node = document.createElement('article');
    if (mine) node.className = 'mine';
    else node.append(element('strong','Аня'));
    const content = element('span',text);
    node.append(content);
    $('#messages').append(node);
    const update = value => { content.textContent=value; log.scrollTop=log.scrollHeight; };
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
            const pcm=new Int16Array(await (await api('speak',{text:chunk})).arrayBuffer());
            if(id!==generation) return;
            if(!pcm.length || ctx.state!=='running') throw Error();
            const buffer=ctx.createBuffer(1,pcm.length,22050);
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
        u.voice=voice; u.lang='ru-RU'; u.onboundary=()=>pulse(.85);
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
    sound=!sound; localStorage.setItem('sound',sound?'on':'off'); volume();
    if(!sound && document.body.dataset.mode==='talk'){ stopOutput(); readyToListen(); }
    if(!controller && !recording && document.body.dataset.mode==='idle') show(sound?'Голос включён':'Только текст');
};
volume();
function status(phase) {
    loading=phase==='loading';
    $('#status').className=phase;
    $('#status').textContent=loading?'Загрузка модели':phase==='offline'?'Нет связи':'На устройстве';
    clearTimeout(polling);
    if (loading) polling=setTimeout(async()=>{
        try { status((await (await api('phase')).json()).phase); }
        catch { status('offline'); }
    },3000);
}
async function refresh(history = false) {
    state = await (await api('state')).json();
    $('#title').textContent = state.user.chat;
    status(state.online ? state.phase : 'offline');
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
    const inputs = fields.map(([label, value, max]) => {
        const input = document.createElement(max > 100 ? 'textarea' : 'input');
        input.value = value; input.maxLength = max;
        if (max > 100) input.rows = 5;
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
        mode('thinking',loading?'Загружаю модель…':'Думаю…');
    }
    icon($('#send'),'stop','Остановить');
    const timer=setInterval(()=>{
        if (!silent && !partial && !dlg.open) {
            const secs=Math.floor((Date.now()-start)/1000);
            mode('thinking',loading?'Загружаю модель…':'Думаю…',secs+' с'+(secs>5?' · Нажмите квадрат для остановки':''));
        }
    },1000);
    try {
        const response=await api('ask',{text},signal);
        let carry='';
        const reader=response.body.pipeThrough(new TextDecoderStream()).getReader();
        while(true) {
            const {value,done}=await reader.read();
            if(done) break;
            const rows=(carry+value).split('\n'); carry=rows.pop();
            for(const row of rows) {
                const event=JSON.parse(row);
                if(event.type==='delta') {
                    if (!partial) { current=bubble('',false); mode('thinking','Отвечаю…'); }
                    partial+=event.text;
                    current.update(partial);
                    preview(partial.slice(-150));
                } else if(event.type==='confirm'){
                    const allow=!!(await dialog('Подтвердите действие',event.prompt,[],'Разрешить'));
                    await api('decision',{id:event.id,allow},signal);
                } else if(event.type==='error') throw Error(event.text);
                else if(!silent) {
                    answer=event.text;
                    if(current)current.finish(answer,event.actions);
                    else bubble(answer,false,event.actions);
                    preview(answer);
                }
            }
        }
        if(!answer && !silent) throw Error('Нет ответа. Проверьте Ollama.');
        if(loading && partial) status('ready');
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
    const result = await dialog('Память и профиль','Эти данные и история чатов хранятся на вашем ПК. Очистите поля, чтобы сбросить профиль.',[
        ['Как к вам обращаться',state.user.name,60],['Что Ане стоит помнить',state.user.preferences,500]]);
    if (result) { await ask('/name ' + result[0],true); await ask('/memory ' + result[1],true); }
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
    const attempt=++generation;
    mode('request','Подключаю микрофон…');
    let stream,ctx,node,timeout,interval;
    const close=()=>{
        clearTimeout(timeout);clearInterval(interval);recording=null;
        stream?.getTracks().forEach(t=>t.stop());node?.disconnect();ctx?.close();
    };
    try {
        stream=await navigator.mediaDevices.getUserMedia({audio:{echoCancellation:true,noiseSuppression:true}});
        if(attempt!==generation || document.hidden){close();idle('Запись отменена');return;}
        ctx=new AudioContext({sampleRate:16000});
        await ctx.audioWorklet.addModule('/pcm.js');
        await ctx.resume();
        if(attempt!==generation || document.hidden){close();idle('Запись отменена');return;}
        node=new AudioWorkletNode(ctx,'pcm');
        const samples=[];
        let last=0, hits=0;
        node.port.onmessage=e=>{
            if (!recording) return;
            const data=e.data;
            samples.push(...data);
            const rms=Math.sqrt(data.reduce((a,x)=>a+x*x,0)/data.length)/32768;
            pulse(rms*9);
            if (rms>.018) {last=Date.now();hits++;}
        };
        ctx.createMediaStreamSource(stream).connect(node).connect(ctx.destination);
        mode('listen','Слушаю','После паузы отправлю фразу · Esc — отмена');
        const finish=async cancel=>{
            if(recording!==finish) return;
            close();
            if(cancel){ idle('Запись отменена');return; }
            if(samples.length<2000){ idle('Запись слишком короткая');return; }
            mode('thinking','Распознаю речь…');
            controller=new AbortController();
            let words;
            try {
                words=(await (await api('voice',new Int16Array(samples.slice(0,480000)),controller.signal)).json()).text;
            } catch(e) { idle(e.name==='AbortError'?'Остановлено':'Не удалось распознать речь');return; }
            finally {controller=null;}
            if(!words?.trim()){ idle('Не расслышала. Попробуйте ещё раз.');return; }
            await ask(words,false,true);
        };
        recording=finish;
        interval=setInterval(()=>{if(hits>7 && Date.now()-last>1150)finish(false);},90);
        timeout=setTimeout(()=>finish(false),30000);
    } catch(e){close();idle('Проверьте разрешение на микрофон в Windows и браузере.');}
}
sphere.onclick=mic.onclick=listen;
document.addEventListener('visibilitychange',()=>{if(document.hidden){loop(false);if(recording)recording(true);}});
window.speechSynthesis?.getVoices();
idle();
refresh(true).catch(e=>idle(e.message));
