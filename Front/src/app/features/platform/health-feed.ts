import { Injectable,inject,signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Subject,merge,timer,shareReplay,exhaustMap,EMPTY,catchError,finalize } from 'rxjs';

export interface Service {
  id:string; name:string; external:boolean; state:string; ms:number;
  checks:{label:string;state:string;value:string}[];
  days:(string|null)[]; availability:number|null; latency:number[];
}
interface Report {
  jobs:null|{servers:number;enqueued:number;processing:number;failed:number;succeeded:number;
    tasks:{id:string;name:string;cron:string;lastExecution:string|null;nextExecution:string|null;ms:number|null;lastJobState:string|null}[]};
  deployed:string|null;now:string; build:string; services:Service[];
  periods:{n:number;up:number|null;p95:number|null;trend:number[]}[];
  counters:Record<string,number>;series:Record<string,number[]>;
  events:{title:string;status:string;at:string;closed:string|null}[];
}
@Injectable({providedIn:'root'})
export class HealthFeed {
  readonly http=inject(HttpClient);
  readonly refresh=new Subject<void>();
  readonly busy=signal(false);
  readonly failed=signal(false);
  readonly stream=merge(timer(0,30000),this.refresh).pipe(exhaustMap(()=>{
    this.busy.set(true);
    this.failed.set(false);
    return this.http.get<Report>('/api/plataforma/estado').pipe(
      catchError(()=>{this.failed.set(true);return EMPTY}),
      finalize(()=>this.busy.set(false)));
  }),shareReplay({bufferSize:1,refCount:true}));
}
