namespace PCEngine
{
    public sealed partial class JsView
    {
        /// <summary>
        /// What stays in the page while PCEngine looks at it: numbers for its objects, and what is inside them. Nothing of it is reachable for the game; only the debugger holds on to it.
        /// Plain enough for the browsers of 2018, which old games still ship.
        /// </summary>
        const string Helper = """
            (function(){
            var objs=[null],of=new WeakMap(),label=new WeakMap(),keys=[null],WR=typeof WeakRef=="function",gp=Object.getPrototypeOf,gd=Object.getOwnPropertyDescriptor,gn=Object.getOwnPropertyNames,OP=Object.prototype,FP=Function.prototype,text=FP.toString;
            var libs={PIXI:1,Phaser:1,THREE:1,jQuery:1,$:1,_:1,createjs:1,Howl:1,Howler:1,React:1,ReactDOM:1,Vue:1,BABYLON:1,Matter:1,Box2D:1,planck:1,gsap:1,TweenMax:1,TweenLite:1,LZString:1,pako:1,FPSMeter:1,localforage:1,Module:1,Stats:1,dat:1,p5:1,PF:1,moment:1,io:1,Tone:1,CANNON:1,Ammo:1,p2:1};
            var skip={chrome:1,nw:1,require:1,process:1,global:1,Buffer:1,module:1,exports:1,root:1,__dirname:1,__filename:1,setImmediate:1,clearImmediate:1,GLOBAL:1,window:1,self:1};
            function isObj(v){return v!==null&&(typeof v=="object"||typeof v=="function")}
            function id(o,from){var i=of.get(o);if(i===undefined){i=objs.length;of.set(o,i);objs.push(WR?new WeakRef(o):o);keys.push(null)}if(from&&!label.has(o))label.set(o,from);return i}
            function at(i){var o=objs[i];return WR&&o?o.deref():o}
            function native(f){try{return /\{\s*\[native code\]\s*\}\s*$/.test(text.call(f).slice(-40))}catch(e){return true}}
            function members(f){var p=gd(f,"prototype");p=p&&p.value;return isObj(p)?gn(p).length:0}
            function isClass(f){try{return typeof f=="function"&&!native(f)&&(members(f)>1||/^class\b/.test(text.call(f)))}catch(e){return false}}
            function fname(f){var n=gd(f,"name");n=n&&n.value;return typeof n=="string"&&n?n:""}
            function maker(o){for(var p=gp(o),n=0;p&&p!==OP&&n<20;p=gp(p),n++){var c=gd(p,"constructor");c=c&&c.value;if(typeof c=="function"&&c.prototype===p)return c}return null}
            function cls(o){if(typeof o=="function")return label.get(o)||fname(o)||"function";if(Array.isArray(o))return label.get(o)||"Array";var c=maker(o);return c?label.get(c)||fname(c)||"unnamed class":label.get(o)||(gp(o)===null?"Object":"Object")}
            function host(o){return typeof EventTarget!="undefined"&&o instanceof EventTarget&&native(maker(o)||Object)||o===window}
            function list(i,o){var ks=keys[i]||(keys[i]=[]),have=ks.have||(ks.have=new Set());function add(t,k,n){var h=t+":"+n;if(!have.has(h)&&ks.length<1000){have.add(h);ks.push([t,k,n])}}
             var n,arr=Array.isArray(o),view=ArrayBuffer.isView(o)&&!(o instanceof DataView);if(arr||view){for(n=0;n<Math.min(o.length,500);n++)add(0,n,"["+n+"]");return ks}
             if(o instanceof Map){n=0;o.forEach(function(v,k){if(n++<500)add(2,k,isObj(k)?"["+cls(k)+" #"+id(k)+"]":"["+(typeof k=="string"?JSON.stringify(k):String(k))+"]")})}
             if(o instanceof Set){for(n=0;n<Math.min(o.size,500);n++)add(3,n,"("+n+")")}
             if(o===window){return ks}gn(o).forEach(function(k){if(typeof o=="function"&&/^(length|name|prototype|arguments|caller)$/.test(k))return;add(0,k,k)});
             if(!host(o))for(var p=gp(o),d=0;p&&p!==OP&&p!==FP&&d<20;p=gp(p),d++)gn(p).forEach(function(k){if(k=="__proto__")return;var g=gd(p,k);if(g&&g.get&&g.set)add(1,k,k)});return ks}
            function value(o,e){if(e[0]==2)return o.get(e[1]);if(e[0]==3){var n=0,r;o.forEach(function(v){if(n++==e[1])r=v});return r}return o[e[1]]}
            function size(o){try{return Array.isArray(o)||ArrayBuffer.isView(o)?Math.min(o.length||0,500):o instanceof Map||o instanceof Set?Math.min(o.size,500):gn(o).length}catch(e){return 0}}
            function enc(v,from){switch(typeof v){case"undefined":return["u"];case"number":return["n",isFinite(v)?v:String(v)];case"boolean":return["b",v?1:0];case"string":return["s",v.length>2000?v.slice(0,2000):v];case"bigint":return["g",String(v)];case"symbol":return["y",String(v)];
             case"function":return["f",id(v),label.get(v)||fname(v)||"function"];default:return v===null?["l"]:["o",id(v,maker(v)&&!Array.isArray(v)||typeof from!="string"?undefined:from),cls(v),size(v)]}}
            function dec(v){return v[0]=="o"?at(v[1]):v[0]=="l"?null:v[0]=="u"?undefined:v[0]=="n"?+v[1]:v[0]=="b"?!!v[1]:v[1]}
            function mine(k){if(skip[k]===1||/^\d+$/.test(k)||/^pce[0-9a-f]{32}$/.test(k))return null;var d=gd(window,k);return d&&!d.get&&d.enumerable&&isObj(d.value)&&!(typeof d.value=="function"&&native(d.value))?d:null}
            function args(f){try{var s=text.call(f).replace(/\/\*[\s\S]*?\*\//g,""),i=s.indexOf("("),one=/^(?:async\s+)?([\w$]+)\s*=>/.exec(s);if(one)return[one[1]];if(i<0||native(f))return[];for(var d=0,j=i,o=[],from=i+1;j<s.length;j++){var c=s[j];if(c=="("||c=="["||c=="{")d++;else if(c==")"||c=="]"||c=="}"){if(--d==0){if(s.slice(from,j).trim())o.push(s.slice(from,j));break}}else if(c==","&&d==1){o.push(s.slice(from,j));from=j+1}}return o.map(function(x){return x.trim().replace(/\s+/g," ").slice(0,40)}).slice(0,20)}catch(e){return[]}}
            return {
             at:at,
             look:function(ids){return ids.map(function(i){var o=at(i);if(!isObj(o))return null;var me=label.get(o);return list(i,o).map(function(e){var v;try{v=value(o,e)}catch(x){return[e[2],"e",String(x&&x.message||x)]}return[e[2]].concat(enc(v,e[0]==0&&me?me+(e[2][0]=="["?e[2]:"."+e[2]):e[2]))})})},
             set:function(i,n,v){var o=at(i),e=keys[i]&&keys[i][n];if(!isObj(o)||!e)return false;if(e[0]==2)o.set(e[1],dec(v));else if(e[0]==3)return false;else o[e[1]]=dec(v);return true},
             names:function(ids){return ids.map(function(i){var o=at(i);return isObj(o)?[cls(o),size(o)]:null})},
             kin:function(i){var o=at(i);if(typeof o!="function"){o=isObj(o)?maker(o):null}return o?id(o):0},
             classes:function(lex){var out=[],seen=new Set(),q=[];function lib(n){return libs[n.split(".")[0]]?n.split(".")[0]:""}
              function put(o,n,kind,up){if(seen.has(o)||out.length>6000)return false;seen.add(o);label.set(o,n);out.push([id(o),n,kind,up||"",lib(n)]);return true}
              function parent(f){var p=gp(f);if(typeof p=="function"&&p!==FP)return cls(p);p=f.prototype&&gp(f.prototype);if(!p||p===OP)return"";var c=gd(p,"constructor");return c&&c.value&&c.value!==f?cls(c.value):""}
              function take(n,v,deep){if(!isObj(v)||v===window||seen.has(v))return;if(typeof v=="function"){if(isClass(v)){if(put(v,n,"c"))q.push([v,n,deep])}else if(!native(v)&&deep==0)loose++;return}if(host(v))return;var plain=!maker(v);if(Array.isArray(v)&&deep>0)return;if(put(v,n,"o",plain?"":cls(v))&&deep<(lib(n)?2:3)&&!Array.isArray(v))q.push([v,n,deep])}
              var loose=0;lex.forEach(function(p){take(p[0],p[1],0)});gn(window).forEach(function(k){var d=mine(k);if(d)take(k,d.value,0)});
              while(q.length){var x=q.shift(),o=x[0];gn(o).slice(0,3000).forEach(function(k){if(k=="prototype"||k=="caller"||k=="arguments")return;var d;try{d=gd(o,k)}catch(e){return}if(d&&!d.get&&isObj(d.value))take(x[1]+(/^[\w$]+$/.test(k)?"."+k:"["+JSON.stringify(k)+"]"),d.value,x[2]+1)})}
              out.forEach(function(e){if(e[2]=="c"){var o=at(e[0]);if(o)e[3]=parent(o)}});if(loose)out.unshift([id(window),"window","w","",""]);return out},
             more:function(all){var out=[];for(var n=0;n<all.length&&out.length<8000;n++){var f=all[n];if(of.has(f)&&label.has(f)||!isClass(f))continue;var p=f.prototype&&gp(f.prototype),c=p&&p!==OP&&gd(p,"constructor");out.push([id(f),fname(f)||"unnamed","c",c&&c.value&&c.value!==f?cls(c.value):"",""])}return out},
             ids:function(a,max){var o=[];for(var n=0;n<a.length&&o.length<max;n++)if(isObj(a[n])&&!gd(a[n],"constructor"))o.push([id(a[n]),cls(a[n]),size(a[n])]);return o},
             proto:function(i){var o=at(i);return typeof o=="function"?o.prototype:null},
             methods:function(i){var o=at(i),out=[],seen=new Set();if(!isObj(o))return out;function put(owner,n,f,st){if(typeof f!="function"||n=="constructor"&&owner===null||seen.has((st?"s":"")+n))return;seen.add((st?"s":"")+n);out.push([id(f),n,owner,args(f),st?1:0,native(f)?1:0])}
              function own(x,owner,st){gn(x).slice(0,2000).forEach(function(k){if(st&&/^(prototype|caller|arguments|length|name)$/.test(k))return;var d;try{d=gd(x,k)}catch(e){return}if(!d)return;if(d.get||d.set){return}if(!(k=="constructor"))put(owner,k,d.value,st)})}
              if(o===window){gn(o).forEach(function(k){var d=mine(k);if(d&&typeof d.value=="function"&&!isClass(d.value))put("window",k,d.value,1)});return out}
              if(typeof o=="function"){own(o,cls(o),true);var p=o.prototype,n=0;for(;p&&p!==OP&&n<20;p=gp(p),n++){var c=gd(p,"constructor");own(p,c&&typeof c.value=="function"?cls(c.value):"?",false)}return out}
              own(o,cls(o),false);for(var p2=gp(o),m=0;p2&&p2!==OP&&p2!==Array.prototype&&m<20;p2=gp(p2),m++){var c2=gd(p2,"constructor");own(p2,c2&&typeof c2.value=="function"?cls(c2.value):"?",false)}return out},
             speak:function(i){var o=at(i);Object.defineProperty(window,"it",{value:o,configurable:true,writable:true})},hush:function(){delete window.it},
             tell:function(v,deep){if(typeof v=="string")return v;if(!isObj(v))return typeof v=="symbol"?String(v):Object.is(v,-0)?"0":String(v);if(v===window)return"window";if(v instanceof Error)return String(v);var h=cls(v)+" #"+id(v);if(deep)return h;if(typeof v=="function")return h+"("+args(v).join(", ")+")";
              var me=this,l=list(id(v),v),s=l.slice(0,8).map(function(e){var x;try{x=value(v,e)}catch(q){x="?"}return(e[2][0]=="["&&Array.isArray(v)?"":e[2]+": ")+(typeof x=="string"?JSON.stringify(x.slice(0,60)):me.tell(x,true))});return h+" { "+s.join(", ")+(l.length>8?", \u2026":"")+" }"},
             kinId:function(f){return id(f)},
             text:function(i){var o=at(i);return typeof o=="function"&&!native(o)?text.call(o):""},
             road:function(i,lex){var goal=at(i),seen=new Set(),q=[],end=Date.now()+1500,hit=null;function put(o,w){if(hit||!isObj(o)||seen.has(o)||o===window||typeof o=="function"&&native(o))return;try{if(host(o))return}catch(e){return}seen.add(o);if(o===goal)hit=w;q.push([o,w])}
              function own(o,f){var a=gn(o);for(var n=0;n<a.length&&n<20000&&!hit;n++){var d;try{d=gd(o,a[n])}catch(e){continue}if(d&&!d.get&&isObj(d.value)&&!(typeof o=="function"&&/^(prototype|caller|arguments)$/.test(a[n])))put(d.value,f(a[n]))}}
              lex.forEach(function(p){if(p[0])put(p[1],p[0])});gn(window).forEach(function(k){var d=/^[A-Za-z_$][\w$]*$/.test(k)&&mine(k);if(d)put(d.value,k)});
              for(var n=0;n<q.length&&!hit&&Date.now()<end;n++)own(q[n][0],function(k){return q[n][1]+(/^\d+$/.test(k)?"["+k+"]":/^[A-Za-z_$][\w$]*$/.test(k)?"."+k:"["+JSON.stringify(k)+"]")});return hit||""},
             around:function(all,src,spots){var best=spots.map(function(){return null});for(var n=0;n<all.length;n++){var f=all[n],t;if(native(f))continue;try{t=text.call(f)}catch(e){continue}if(src.indexOf(t)<0)continue;
              spots.forEach(function(s,k){for(var i=src.indexOf(t);i>=0&&i<=s[0];i=src.indexOf(t,i+1))if(i+t.length>=s[1]&&(!best[k]||t.length<best[k][1])){best[k]=[i,t.length,/^class\b/.test(t)?1:0]}})}return best},
             home:function(i){var f=at(i),r=null;objs.some(function(x,n){var o=n&&at(n);if(typeof o!="function"||!o.prototype)return false;var p=o.prototype;if(p!==f&&gn(p).some(function(k){var d=gd(p,k);return d&&(d.value===f||d.get===f||d.set===f)})){r=gp(p);return true}if(gn(o).some(function(k){var d=gd(o,k);return d&&(d.value===f||d.get===f||d.set===f)})){r=gp(o);return true}return false});return r},
             same:function(all,t){var o=[];for(var n=0;n<all.length&&o.length<60;n++){var f=all[n];try{if(!native(f)&&text.call(f)===t)o.push(id(f))}catch(e){}}return o},
             swap:function(all,was,now){var n=0;was=at(was);now.name!==was.name&&Object.defineProperty(now,"name",{value:was.name,configurable:true});gn(was).forEach(function(k){if(/^(length|name|prototype|arguments|caller)$/.test(k))return;try{Object.defineProperty(now,k,gd(was,k))}catch(e){}});if(was.hasOwnProperty("prototype")&&now.hasOwnProperty("prototype")&&gd(was,"prototype").writable){now.prototype=was.prototype;if(was.prototype&&was.prototype.constructor===was)was.prototype.constructor=now}
              for(var i=0;i<all.length;i++){var o=all[i];if(o===was||o===objs)continue;try{gn(o).forEach(function(k){var d=gd(o,k),t=false;if(!d)return;if(d.value===was){d.value=now;t=true}if(d.get===was){d.get=now;t=true}if(d.set===was){d.set=now;t=true}if(!t)return;if(d.configurable)Object.defineProperty(o,k,d);else if(d.writable)o[k]=now;else return;n++});if(o instanceof Map)o.forEach(function(v,k){if(v===was){o.set(k,now);n++}})}catch(e){}}label.has(was)&&label.set(now,label.get(was));return n},
             run:function(f,i,k){return f(at(i),at(k))},
             any:function(i){var o=at(i);if(typeof o=="function"){if(!native(o))return o;return null}if(!isObj(o))return null;var c=maker(o);if(c&&!native(c))return c;var r=null;gn(o).some(function(k){var d=gd(o,k);if(d&&typeof d.value=="function"&&!native(d.value)){r=d.value;return true}});return r}
            }})()
            """;
    }
}
