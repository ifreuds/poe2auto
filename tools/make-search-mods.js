// Makes search-mods.json: for every waystone, tablet and gear modifier the shortest text that finds it in the game's stash search
// and finds no other modifier. It only needs the app's own data files. Run it again when they change: node tools/make-search-mods.js
// TestSearch.cs checks every text against every other modifier.
const fs=require('fs'),R=require('path').join(__dirname,'..')+'/',J=f=>JSON.parse(fs.readFileSync(R+f,'utf8'));
const norm=t=>t.replace(/\(\d+(\.\d+)?-\d+(\.\d+)?\)|\d+(\.\d+)?/g,'#').toLowerCase().trim();
const esc=s=>s.replace(/[.*+?^$()[\]{}|\\]/g,'\\$&');
const out=c=>{let s=c;let a='',z='';if(s[0]==='\n'){a='^';s=s.slice(1);}if(s.endsWith('\n')){z='$';s=s.slice(0,-1);}s=esc(s);if(a==='')s=s.replace(/^#/,'\\d');return a+s.replace(/#/g,'\\d+')+z;};
function frag(own,joined,noS,deep){ // shortest piece of one of its lines that no other line has
  let best=null,cost=1e9;
  for(const o of own){const t='\n'+o+'\n';
    for(let i=0;i<t.length;i++)for(let n=5;n<=t.length-i;n++){
      const c=t.slice(i,i+n),core=c.replace(/\n/g,'');
      if(core.length<5)continue; if(!deep&&(core.lastIndexOf('#')>0||c[0]==='\n'&&!/[a-z]/.test(c[1])))break;
      if(/^ | $/.test(core))continue;
      if(!/[a-z]* ?[a-z]* [a-z]+ [a-z]|[^a-z ]/.test(c)&&core.length<7)continue; // two words of a rare item's name could match
      if(noS&&/[a-z]s( |$)/.test(core))continue;
      const k=out(c).length+(/^[a-z]+$/.test(core)?1.5:0)+(/^(ed|s|er) [a-z]+$/.test(core)?1.5:0)+(c.endsWith('\n')?3:0);
      if(k>=cost)continue; if(joined.includes(c))continue; best=c;cost=k;break;}}
  return best||(deep?null:frag(own,joined,noS,true));}
const D={};
function domain(name,mods,extra){ // mods: {t,lines,affix,cls,num}
  const all=[...new Set(mods.flatMap(m=>m.lines).concat(extra.map(norm)))];
  for(const m of mods){const joined='\n'+all.filter(x=>x!==m.lines[0]&&!(m.one&&m.lines.includes(x))&&!(m.same||[]).includes(x)).join('\n')+'\n';
    const f=frag(m.one?m.lines:[m.lines[0]],joined,m.one); if(!f){console.log('NO FRAGMENT',name,m.t);continue;} m.f=out(f); m.hash=f.includes('#');
    const line=m.lines.find(l=>('\n'+l+'\n').includes(f)); m.line=line;
    const n=(line.match(/#/g)||[]).length; m.num=n===1&&m.range?(m.hash?'#':line.indexOf('#')<('\n'+line+'\n').indexOf(f)-1+0?'<':'>'):''; }
  D[name]=mods.filter(m=>m.f); return all;}
const rng=t=>/\(\d+(\.\d+)?-\d+(\.\d+)?\)/.test(t);
const way=J('waystone-mods.json');
const wx=['Item Class: Waystones','Rarity: Rare','Rarity: Magic','Rarity: Normal','Waystone (Tier 15)','Monster Level: 79','Revives Available: 2 (augmented)','Item Rarity: +10% (augmented)','Pack Size: +26% (augmented)','Monster Rarity: +25% (augmented)','Monster Effectiveness: +13% (augmented)','Waystone Drop Chance: +70% (augmented)','Item Level: 82','Unidentified','Corrupted','Can be used in a Map Device, allowing you to enter a Map. Waystones can only be used once.','Players in Area are 20% Delirious',...way.map(m=>m.Name)];
const wm=way.map(m=>({t:m.Text.replace('; ',' / '),lines:m.Text.split('; ').map(norm),p:m.Affix==='prefix'?1:0,range:rng(m.Text),n:m.Name,sh:m.Short}));
// both lines start with "Monsters have" in the game
const pr=['Waystone Drop Chance','Item Rarity','Pack Size','Monster Rarity','Monster Effectiveness'];
domain('way',wm,wx);
D.props=pr.map(p=>{const l=norm(p+': +10% (augmented)');const o=wx.map(norm).filter(x=>x!==l).concat(wm.flatMap(m=>m.lines));return {t:p,f:out(frag([norm(p)+':'],'\n'+o.join('\n')+'\n'))};});
const tab=J('tablet-mods.json'),types=['Breach','Expedition','Delirium','Ritual','Overseer','Abyss','Temple','Irradiated'];
const tx=['Item Class: Tablet','Rarity: Rare','Rarity: Magic','Rarity: Normal','Item Level: 80','Adds Abysses to a Map','Adds Ritual Altars to a Map','Adds Breaches to a Map','Adds Vaal Beacons to a Map','Adds Expeditions to a Map','Adds a Mirror of Delirium to a Map','Adds Irradiated to a Map','Empowers the Map Boss of a Map','10 uses remaining','Unidentified','Corrupted','Can be used in a personal Map Device to add modifiers to a Map.',...types.map(t=>t+' Tablet'),...tab.map(m=>m.Name).filter(Boolean)];
const seen={},tm=[];
for(const m of tab){let k=m.Text;const add=/^Map contains (an|1|\(1-2\)) additional (Shrine|Strongbox|Essence|Azmeri Spirit)/.exec(k);
  if(add){const key='add '+add[2];if(seen[key]){seen[key].cls.push(...m.Types);seen[key].lines.push(norm(k));continue;}
    seen[key]={t:'Map contains additional '+(add[2]==='Strongbox'?'Strongboxes':add[2]+'s'),lines:[norm(k)],p:m.Affix==='prefix'?1:0,range:false,cls:[...m.Types],one:true,n:m.Name,sh:'Additional '+(add[2]==='Strongbox'?'Strongboxes':add[2]+'s')};tm.push(seen[key]);continue;}
  tm.push({t:k,lines:[norm(k)],p:m.Affix==='prefix'?1:0,range:rng(k),cls:m.Types,one:/\(1-/.test(k),n:m.Name,sh:m.Short});}
domain('tab',tm,tx);
const g=J('gear-data.json'),gm={};
g.Kinds.forEach(k=>k.Mods.forEach(i=>{const m=g.Mods[i];m.Text.split(' / ').forEach(l=>{const n=norm(l.replace(/#/g,'(1-2)'));const id=n+(m.Affix==='prefix'?1:0);
  const o=gm[n]||(gm[n]={t:l,lines:[n],p:0,s:0,range:true,cls:new Set()});if(m.Affix==='prefix')o.p=1;else o.s=1;o.cls.add(k.Class);});}));
const gl=Object.values(gm).map(m=>({...m,cls:[...m.cls]}));
const classes=[...new Set(g.Kinds.map(k=>k.Class))];
const gx=['Rarity: Rare','Rarity: Magic','Rarity: Normal','Rarity: Unique','Item Level: 82','Quality: +20% (augmented)','Sockets: S S','Armour: 100 (augmented)','Evasion Rating: 100','Energy Shield: 50','Block chance: 25%','Physical Damage: 10-20 (augmented)','Fire Damage: 10-20 (fire)','Cold Damage: 10-20 (cold)','Lightning Damage: 1-20 (lightning)','Chaos Damage: 1-20','Critical Hit Chance: 7.50%','Attacks per Second: 1.00','Requires: Level 60, 50 Str, 50 Dex, 50 Int','Unidentified','Corrupted',...classes.map(c=>'Item Class: '+c),...g.Bases.map(b=>b.Name),...g.Bases.flatMap(b=>(b.Implicit||'').split(/\n| \/ /)).filter(Boolean),...new Set(g.Mods.flatMap(m=>m.Tiers.map(t=>t.Name)))];
domain('gear',gl,gx);
// Find = the text, Num = where the number stands: '<' before it, '>' after it, '#' in it, '' = no number to ask for
const row=(m,types)=>({Text:m.t,Short:m.sh||'',Find:m.f,Num:m.num,Prefix:!!m.p,Suffix:m.s!==undefined?!!m.s:!m.p,Types:types});
const list=l=>'[\n'+l.map(x=>'    '+JSON.stringify(x)).join(',\n')+'\n  ]';
fs.writeFileSync(R+'search-mods.json','{\n  "Props": '+list(D.props.map(p=>({Text:p.t,Find:p.f})))+',\n  "Classes": '+JSON.stringify(classes)+',\n  "Way": '+list(D.way.map(m=>row(m,[])))+',\n  "Tab": '+list(D.tab.map(m=>row(m,[...new Set(m.cls)])))+',\n  "Gear": '+list(D.gear.map(m=>row(m,m.cls)))+'\n}\n');
for(const k of ['way','tab','gear'])console.log(k,D[k].length,'modifiers,',(D[k].reduce((a,m)=>a+m.f.length,0)/D[k].length).toFixed(1),'characters each');
