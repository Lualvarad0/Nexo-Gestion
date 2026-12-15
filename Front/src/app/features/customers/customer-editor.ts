import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, computed, inject, signal } from '@angular/core';
import { FormArray, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { VisitMap } from '../visits/visit-map';
import { CustomerPreview, initials } from './customer-preview';
import { checkDocument, type IdentificationType } from './identification';
import { CustomerVerification } from './customer-verification';

const labels = { Cedula:'Cédula', RucNatural:'RUC', Ruc:'RUC', Pasaporte:'Pasaporte', Exterior:'Del exterior', ConsumidorFinal:'Consumidor final' };
@Component({
  selector:'nx-customer-editor',
  imports:[CustomerPreview, ReactiveFormsModule, LucideDynamicIcon, CustomerVerification, VisitMap],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl:'./customer-editor.html',
  styleUrl:'./customer-editor.css'
})
export class CustomerEditor {
  readonly icons = ICONS;
  readonly initials = initials;
  readonly labels = labels;
  readonly people = signal<{id:string;name:string}[]>([]);
  readonly id = signal<string | undefined>(undefined);
  private readonly fb = inject(NonNullableFormBuilder);
  point() {
    return this.fb.group({alias:'', address:'', city:'', reference:'', contactName:'', contactPhone:'',
      latitude:this.fb.control<number|null>(null), longitude:this.fb.control<number|null>(null)});
  }
  contact() {
    return this.fb.group({name:['',Validators.required], role:'ApruebaPresupuestos', mobile:'', email:['',Validators.email]});
  }
  readonly contacts = new FormArray<ReturnType<CustomerEditor['contact']>>([]);
  readonly branches = new FormArray<ReturnType<CustomerEditor['point']>>([]);
  readonly main = this.point();
  readonly form = this.fb.group({
    company:false, type:this.fb.control<IdentificationType>('Cedula'), number:'', firstNames:'', lastNames:'', birthDate:'',
    legalName:'', tradeName:'', taxpayerType:'Sociedad', mobile:'', landline:'', email:['',Validators.email],
    acceptsWhatsApp:false, prefersCall:false, contacts:this.contacts, main:this.main, branches:this.branches,
    terms:'Contado', creditDays:30, priceList:'General', billingEmail:['',Validators.email], source:'', salespersonId:'',
    tags:this.fb.control<string[]>([]), notes:''
  });
  readonly f = this.form.controls;
  private readonly changes = toSignal(this.form.valueChanges);
  readonly v = computed(() => { this.changes(); return this.form.getRawValue(); });
  readonly name = computed(() => {
    const v=this.v();
    return this.final()?'Consumidor final':(v.company?v.legalName:v.firstNames+' '+v.lastNames).trim();
  });
  readonly types = computed<IdentificationType[]>(()=>this.v().company?['Ruc','Exterior']:['Cedula','RucNatural','Pasaporte','ConsumidorFinal']);
  readonly final = computed(()=>this.v().type==='ConsumidorFinal');
  readonly result = computed(()=>checkDocument(this.v().type,this.v().number));
  readonly doc = computed(()=>this.result().valida?labels[this.v().type]+' '+this.v().number:'');
  readonly missing = computed(()=>{
    const v=this.v();
    if(this.final()) return [];
    return [!this.doc()?'identificación':'', !(v.company?v.legalName:v.firstNames).trim()?'nombre':'',
      !/^9\d{8}$/.test(this.local(v.mobile))?'celular':'',
      !v.email.trim() || this.f.email.invalid?'correo':'', !v.main.address.trim()?'dirección':''].filter(Boolean);
  });
  local(n:string){return n.replace(/\D/g,'').replace(/^(593|0)/,'');}
  readonly active = signal(1);
  readonly map = signal(-2);
  readonly editing = signal(-1);
  readonly tags = signal(['Frecuente','Convenio','Paga tarde','VIP']);
  readonly adding = signal(false);
  readonly sections = computed(()=>{
    const v=this.v(), m=this.missing();
    return [
      {i:1,name:'Identificación',done:!!this.doc() && !m.includes('nombre')},
      {i:2,name:'Contacto',done:!m.includes('celular')&&!m.includes('correo')},
      {i:3,name:'Personas de contacto',done:v.contacts.length>0&&this.contacts.valid},
      {i:4,name:'Dirección',done:!m.includes('dirección')},
      {i:5,name:'Ventas y cobro',done:this.f.terms.dirty||v.terms==='Credito'},
      {i:6,name:'Más datos',done:!!(v.notes||v.source||v.salespersonId||v.tags.length)}
    ].filter(s=>s.i===1 || (!this.final() && (s.i!==3 || v.company)));
  });
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  constructor(){
    const destroy=inject(DestroyRef);
    afterNextRender(()=>{
      const observer=new IntersectionObserver(entries=>{
        for(const e of entries) if(e.isIntersecting) this.active.set(Number(e.target.id.slice(1)));
      },{rootMargin:'-12% 0px -66% 0px'});
      this.host.nativeElement.querySelectorAll('.sec').forEach((el:Element)=>observer.observe(el));
      destroy.onDestroy(()=>observer.disconnect());
    });
  }
  scroll(i:number){
    const el=this.host.nativeElement.querySelector<HTMLDetailsElement>('#s'+i);
    if(el){ if(i>4) el.open=true; el.scrollIntoView({behavior:'smooth'});this.active.set(i); }
  }
  private readonly numbers=new Map<string,string>();
  choose(type:IdentificationType){
    this.numbers.set(this.v().type,this.v().number);
    this.form.patchValue({type,number:type==='ConsumidorFinal'?'9999999999999':this.numbers.get(type)??''});
    this.form.markAsDirty();
  }
  switchCompany(company:boolean){
    if(company===this.v().company)return;
    this.choose(company?'Ruc':'Cedula');
    this.f.company.setValue(company);
  }
  toggle(tag:string){
    const tags=this.v().tags;
    this.f.tags.setValue(tags.includes(tag)?tags.filter(t=>t!==tag):[...tags,tag]);
    this.form.markAsDirty();
  }
  addTag(raw:string){
    const tag=raw.trim();
    if(tag && !this.tags().includes(tag)){this.tags.update(tags=>[...tags,tag]);this.toggle(tag);}
    this.adding.set(false);
  }
}
